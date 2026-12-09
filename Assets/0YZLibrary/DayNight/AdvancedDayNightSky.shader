Shader "DayNight/AdvancedDayNightSky"
{
    Properties
    {
        [Header(FrontColor)]
        [HDR]_FrontColor0("朝太阳-天空底部",Color)=(0.18743324,0.27322546,0.49056602,1.0)
        [HDR]_FrontColor1("朝太阳-地平线",Color)=(1.2720131,1.331453,1.4562767,1.0)
        [HDR]_FrontColor2("朝太阳-低空",Color)=(0.4764151,0.6458101,1.0,1.0)
        [HDR]_FrontColor3("朝太阳-中空",Color)=(0.15806337,0.40404686,0.9056604,1.0)
        [HDR]_FrontColor4("朝太阳-高空",Color)=(0.12495552,0.30849513,0.6792453,1.0)
        [HDR]_FrontColor5("朝太阳-天顶",Color)=(0.055535786,0.13623697,0.3018868,1.0)
        [Header(BackColor)]
        [HDR]_BackColor0("背太阳-天空底部",Color)=(0.18743324,0.27322546,0.49056602,1.0)
        [HDR]_BackColor1("背太阳-地平线",Color)=(1.0093603,1.120279,1.3587542,1.0)
        [HDR]_BackColor2("背太阳-低空",Color)=(0.5594963,0.67877066,0.9339623,1.0)
        [HDR]_BackColor3("背太阳-中空",Color)=(0.10622107,0.30720985,0.7264151,1.0)
        [HDR]_BackColor4("背太阳-高空",Color)=(0.16838734,0.38746652,0.8301887,1.0)
        [HDR]_BackColor5("背太阳-天顶",Color)=(0.12322002,0.30227578,0.6698113,1.0)
        
        [Header(SkyDistribution)]
        _frontBackDistribution0("高度分布0",Range(-0.1,1.0))=0.015
        _frontBackDistribution1("高度分布1",Range(-0.1,1.0))=0.129
        _frontBackDistribution2("高度分布2",Range(-0.1,1.0))=0.358
        _frontBackDistribution3("高度分布3",Range(-0.1,1.0))=0.779
        
        [Header(Sky Appearance)]
        _Intensity("天空强度",Float)=1
        [HDR]_SkyColorTint("天空颜色染色",Color)=(1,1,1,1)
        _SkyColorExponent("天空颜色指数",Range(0,2))=1.2
        
        [Header(Sun Scattering)]
        [HDR]_SunScatteringColor("太阳散射颜色",Color)=(1,1,1,1)
        _MieScatteringIntensity("Mie前向散射强度",Float)=1
        [HideInInspector]_SunDir("太阳世界方向",Vector)=(0,1,0,0)

        [Header(Sun Disk)]
        _SunTex("太阳贴图",2D)="black"{}
        [HDR]_SunDiscColor("太阳圆盘颜色",Color)=(1,1,1,1)
        _SunScale("太阳尺寸",Range(0,20))=7
        _SunIntensity("太阳圆盘强度",Float)=1
        
        [Header(Moon)]
        [Toggle]_EnableMoon("启用月亮",Float)=1
        _MoonTex("月亮贴图",2D)="black"{}
        _MoonScale("月亮尺寸",Range(0,20))=7
        [HDR]_MoonColor("月亮颜色",Color)=(1,1,1,1)
        _MoonIntensity("月亮强度",Float)=1
        _MoonPhase("月相",Range(-2,2))=0
        [HideInInspector]_MoonDir("月亮世界方向",Vector)=(0,-1,0,0)
        [Header(Moon Glow)]
        [Toggle]_EnableMoonGlow("启用月光晕",Float)=0
        _MoonGlowTex("月光晕贴图",2D)="black"{}
        [HDR]_MoonGlowColor("月光晕颜色",Color)=(1,1,1,1)
        _MoonGlowIntensity("月光晕强度",Float)=1
        
        [Header(Stars And Galaxy)]
        [Toggle]_EnableStars("启用星星",Float)=1
        _StarsTex("星星Cubemap",Cube)="black"{}
        _StarIntensity("星星强度",Float)=1
        [Toggle]_EnableGalaxy("启用银河",Float)=1
        _GalaxyTex("银河Cubemap",Cube)="black"{}
        _GalaxyIntensity("银河强度",Float)=1
        [Toggle]_EnableTwinkling("启用星星闪烁",Float)=1
        _StarsTwinklingTex("星星闪烁噪声Cubemap",Cube)="white"{}
        [Toggle]_EnableDithering("启用天空抖动",Float)=1
    }
    SubShader
    {
        Tags
        {
            "Queue"="Background"//在普通场景物体之前绘制天空
            "RenderType"="Background"//告诉Unity这是背景类型Shader
            "PreviewType"="Skybox"//材质预览使用天空盒模式
            "RenderPipeline"="UniversalPipeline"//限制为URP渲染管线
        }
        Pass
        {
            Name "Advanced Day Night Sky"//天空渲染Pass名称
            Cull Off//关闭背面剔除，保证天空盒内部可见
            ZWrite Off//天空不写入深度缓冲
            ZTest LEqual//天空只绘制在没有更近物体的位置
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0//使用Shader Model 3.0
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_SunTex);SAMPLER(sampler_SunTex);
            TEXTURE2D(_MoonTex);SAMPLER(sampler_MoonTex);
            TEXTURE2D(_MoonGlowTex);SAMPLER(sampler_MoonGlowTex);
            TEXTURECUBE(_StarsTex);SAMPLER(sampler_StarsTex);
            TEXTURECUBE(_GalaxyTex);SAMPLER(sampler_GalaxyTex);
            TEXTURECUBE(_StarsTwinklingTex);SAMPLER(sampler_StarsTwinklingTex);
            CBUFFER_START(UnityPerMaterial)
            half4 _FrontColor0;
            half4 _FrontColor1;
            half4 _FrontColor2;
            half4 _FrontColor3;
            half4 _FrontColor4;
            half4 _FrontColor5;
            half4 _BackColor0;
            half4 _BackColor1;
            half4 _BackColor2;
            half4 _BackColor3;
            half4 _BackColor4;
            half4 _BackColor5;
            half4 _SunDir;
            half _frontBackDistribution0;
            half _frontBackDistribution1;
            half _frontBackDistribution2;
            half _frontBackDistribution3;
            half _Intensity;
            half4 _SkyColorTint;
            half _SkyColorExponent;
            half4 _SunScatteringColor;
            half4 _SunDiscColor;
            half _MieScatteringIntensity;
            half _SunScale;
            half _SunIntensity; 
            half _EnableMoon;
            half _MoonScale;
            half4 _MoonColor;
            half _MoonIntensity;
            half _MoonPhase;
            half4 _MoonDir;
            half _EnableMoonGlow;
            half4 _MoonGlowColor;
            half _MoonGlowIntensity;
            float _EnableStars;
            float _StarIntensity;
            float _EnableGalaxy;
            float _GalaxyIntensity;
            float _EnableTwinkling;
            float _EnableDithering;
            float4x4 _StarsMatrix;//旋转真正的星星和银河
            float4x4 _StarsTwinklingMatrix;//只旋转闪烁噪声
            CBUFFER_END
            
            struct Attributes
            {
                float4 positionOS :POSITION;//天空盒顶点的模型空间位置
            };
            struct Varyings
            {
                float4 positionCS  :SV_POSITION;//传给光栅化阶段的裁剪空间位置
                float3 directionWS :TEXCOORD0;//当前天空像素对应的世界空间方向
                float2 sunUV       :TEXCOORD1;//sunUV 就是每个天空像素采样太阳贴图的位置
                float2 moonUV      :TEXCOORD2;
                float2 moonGlowUV  :TEXCOORD3;
                float3 starDirection :TEXCOORD4;
                float3 twinklingDirection : TEXCOORD5;
            };
            // Mie相位函数，视线越接近太阳方向，返回值越大
            float Mie(float costh,float g)//g 越大，前向散射峰越集中。
            {
                g = min(g,0.9381);
                float k=1.55*g-0.55*g*g*g;
                float kcosth=k*costh;
                return (1.0-k*k)/((4.0*3.14159265)*(1.0-kcosth)*(1.0-kcosth));
            }
            
            //先用圆公式算出月亮每一横行的左右边界，再根据 phase 在每一行里面移动明暗分界线，最后输出一个 0~1 的月相遮罩。
            //使用 moonPhase 推动明暗分界线 moonPhase=0：满月 moonPhase接近1：一侧逐渐消失 moonPhase接近2：接近完全隐藏
           float MoonPhaseFactor(float2 uv,float phase)
            {
                float signedX=uv.x-0.5;//把UV横坐标从0~1移动到-0.5~0.5，使月亮中心X变成0
                if(phase>0.0)
                    signedX=1.0-uv.x-0.5;//phase为正时左右镜像，使月相从相反方向变化
                float absolutePhase=abs(phase);//只保留月相变化程度；phase的正负已经在上面负责控制左右方向

                float verticalDistance=abs(uv.y-0.5);//当前像素所在横行距离月亮中心的垂直距离
                float circleHalfWidth=sqrt(max(0.25-verticalDistance*verticalDistance,0.0));//根据圆公式x²+y²=r²计算当前横行从中心到圆边缘的半宽，r=0.5
                float minimumX=-circleHalfWidth;//当前横行的左边界
                float maximumX=circleHalfWidth;//当前横行的右边界

                float fadeStart=lerp(minimumX,maximumX,absolutePhase*0.5);//根据月相程度，在当前横行中确定明暗渐变开始的位置
                float fadeEnd=lerp(minimumX,maximumX,absolutePhase);//根据月相程度，在当前横行中确定明暗渐变结束的位置

                if(signedX<fadeStart)return 0.0;//渐变开始位置左侧完全隐藏
                if(signedX<fadeEnd&&fadeStart!=fadeEnd)
                    return (signedX-fadeStart)/max(fadeEnd-fadeStart,0.0001);//把fadeStart~fadeEnd归一化到0~1，形成月相的柔和明暗交界
                return 1.0;//超过fadeEnd后完全显示
            }
              float RemapSkyHeight(float value,float minimumValue,float maximumValue)
            {
                return saturate((value-minimumValue)/max(maximumValue-minimumValue,0.0001));//把当前高度从某个范围重新映射到 0~1。
            }
            
           float3 SampleSixLayerColor(float viewHeight,float3 color0,float3 color1,float3 color2,float3 color3,float3 color4,float3 color5)
            {
                float height1=RemapSkyHeight(viewHeight,-0.75,_frontBackDistribution0);
                float height2=RemapSkyHeight(viewHeight,_frontBackDistribution0,_frontBackDistribution1);
                float height3=RemapSkyHeight(viewHeight,_frontBackDistribution1,_frontBackDistribution2);
                float height4=RemapSkyHeight(viewHeight,_frontBackDistribution2,_frontBackDistribution3);
                float height5=RemapSkyHeight(viewHeight,_frontBackDistribution3,1.0);
                float3 sky1=lerp(color0,color1,height1);
                float3 sky2=lerp(sky1,color2,height2);
                float3 sky3=lerp(sky2,color3,height3);
                float3 sky4=lerp(sky3,color4,height4);
                return lerp(sky4,color5,height5);
            }
            
            //在天空颜色中加入人眼很难直接察觉的小噪声，减轻大面积天空渐变产生的色带。
            float3 ScreenSpaceDither(float2 screenPosition)
            {
                float ditherValue=dot(float2(131.0,312.0),screenPosition+_Time.y);
                float3 dither=frac(float3(ditherValue,ditherValue,ditherValue)/float3(103.0,71.0,97.0))-0.5;
                return dither/15.0*0.05;
            }
            Varyings vert(Attributes v)
            {
                Varyings o;//创建顶点着色器输出
                o.positionCS=TransformObjectToHClip(v.positionOS.xyz);//把天空盒顶点转换到裁剪空间
                o.directionWS=TransformObjectToWorldDir(v.positionOS.xyz);//把天空盒顶点方向转换到世界空间
                //把“太阳周围这一小块天空”展开成一个 2D UV 平面，用来贴太阳圆盘纹理。
                float3 sundir=normalize(_SunDir);
                float3 referenceAxis=abs(sundir.y)>0.99?float3(0,0,1):float3(0,-1,0);
                float3 sunRight=normalize(cross(sundir,referenceAxis));
                float3 sunUp=normalize(cross(sundir,sunRight));
                float3 skyDirection = normalize(o.directionWS);//当前像素在世界空间中的方向
                //skyDirection 在太阳的“右方向”上有多少分量？    当前天空像素在太阳的“上方向”有多少分量？
                o.sunUV = float2(dot(sunRight,skyDirection),dot(sunUp,skyDirection)) * (21 - _SunScale) + 0.5;
                
                //计算月亮uv
                float3 moonDir = normalize(_MoonDir.xyz);//月亮的方向信息
                float3 packageMoonForward = - moonDir;//由月亮指向物体
                float3 referenceAxisMoon = abs(packageMoonForward.y) > 0.999? float3(0,0,1) : float3(0,-1,0);//防0判断
                float3 moonRight = normalize(cross(packageMoonForward,referenceAxisMoon));//前方和下方叉乘得到右方 //得到月亮的右向量
                float3 moonUp = normalize(cross(packageMoonForward,moonRight));//前向和左右向叉乘得到上方 //得到月亮的上向量
                //skyDirection : 当前天空像素对应的世界空间观察方向
                //当前天空像素方向在月亮的右方向上有多少分量       当前天空像素方向在月亮的“上方向”有多少分量？
                o.moonUV = float2(dot(moonRight,skyDirection),dot(moonUp,skyDirection)) * (20.7 - _MoonScale) + 0.5;
                o.moonGlowUV = float2(dot(moonRight,skyDirection),dot(moonUp,skyDirection))*(16 - _MoonScale) + 0.5;
                
                //把当前天空像素的世界空间方向转换到Stars局部空间，用于旋转真正的星星和银河Cubemap
                o.starDirection=mul((float3x3)_StarsMatrix,skyDirection);
                //用一张不断变化的旋转矩阵旋转噪声采样方向，只改变闪烁噪声采样位置，不改变星星本身的位置
                o.twinklingDirection=mul((float3x3)_StarsTwinklingMatrix,skyDirection);
                return o;
            }
            
            //-------------------------------frag-------------------------------
            half4 frag(Varyings i):SV_Target
            {
                //viewDir.xyz// → 判断你朝太阳还是背太阳
                float3 viewDir=normalize(i.directionWS);//当前像素在天空中的观察方向
                float3 sunDir=normalize(_SunDir.xyz);//从场景指向太阳的方向
                
                //-sunDir代表太阳对面的天空
                float frontBackFactor=smoothstep(0.0,2.0,saturate(dot(-sunDir,viewDir)));//计算当前视线有多背向太阳
                float3 frontBack0 = lerp(_FrontColor0.rgb, _BackColor0.rgb, frontBackFactor);
                float3 frontBack1 = lerp(_FrontColor1.rgb, _BackColor1.rgb, frontBackFactor);
                float3 frontBack2 = lerp(_FrontColor2.rgb, _BackColor2.rgb, frontBackFactor);
                float3 frontBack3 = lerp(_FrontColor3.rgb, _BackColor3.rgb, frontBackFactor);
                float3 frontBack4 = lerp(_FrontColor4.rgb, _BackColor4.rgb, frontBackFactor);
                float3 frontBack5 = lerp(_FrontColor5.rgb, _BackColor5.rgb, frontBackFactor);
                
                float3 skyColor=SampleSixLayerColor(
                          viewDir.y,frontBack0,frontBack1,frontBack2,
                    frontBack3,frontBack4,frontBack5);
                skyColor*=_Intensity;
                    
                // 下一步的 Mie 散射会插入在这里
                float eyeCos = dot(sunDir,viewDir);
                float fade = saturate(dot(sunDir,viewDir));//视线和太阳方向的夹角
                float mie = Mie(eyeCos,0.45) *_MieScatteringIntensity * fade;//计算相位函数,并叠加强度值和渐变
                skyColor += mie * skyColor * _SunScatteringColor.rgb;//在原天空颜色上增加太阳方向散射。
                
                 skyColor = pow(skyColor * _SkyColorTint.rgb,_SkyColorExponent);
                //太阳位于视线正面时显示,位于天空球背面时隐藏
                float4 sunTex = SAMPLE_TEXTURE2D(_SunTex,sampler_SunTex,i.sunUV);
                float3 sunDisk = sunTex.rgb * fade * sunTex.a;
                // skyColor += sunDisk * _SunDiscColor.rgb  * 10 * _SunIntensity;
                
                //星星默认完全显示
                float starsBehindMoon=1.0;
                float3 finalMoon=0.0;
                float3 finalMoonGlow=0.0;
                if(_EnableMoon>0.5)
                {
                    float3 moonDir=normalize(_MoonDir.xyz);
                    float hideBackMoon=saturate(dot(moonDir,viewDir));//月亮渐隐遮罩
                    float4 moonTexture=SAMPLE_TEXTURE2D(_MoonTex,sampler_MoonTex,i.moonUV)*hideBackMoon;//采样月亮纹理
                    
                    //把月亮贴图Alpha强化成“月亮实际占据区域”遮罩，
                    //即使月亮边缘Alpha较低，也尽量认为这里属于月亮
                    float moonArea=saturate(moonTexture.a*10.0);

                    //把月亮占据遮罩反相成星星可见度：
                    //月亮外部=1，星星正常显示；月亮内部=0，星星被遮挡
                    //这里在MoonPhaseFactor之前计算，因此月亮的暗面同样能够挡住背景星星
                    starsBehindMoon=1.0-saturate(moonArea*5.0);
                    // MoonPhaseFactor 管“月亮哪边亮”；moonArea 管“月亮整个圆盘占哪里”；starsBehindMoon 管“月亮占着的地方不准显示星星”。
                    float moonPhaseMask=MoonPhaseFactor(i.moonUV,_MoonPhase);
                    finalMoon = moonTexture.rgb * moonTexture.a * moonPhaseMask * _MoonColor.rgb * _MoonIntensity;

                    if(_EnableMoonGlow>0.5)
                    {
                        float4 moonGlowTexture=
                            SAMPLE_TEXTURE2D(_MoonGlowTex,sampler_MoonGlowTex,i.moonGlowUV)*hideBackMoon * 1.8;
                        float2 glowOffset=i.moonGlowUV-0.5;
                        float glowDistance=length(glowOffset)*2.0;
                        float glowSoftMask=1.0-smoothstep(0.2,1,glowDistance);
                        float glowAlpha=moonGlowTexture.a*glowSoftMask;
                        finalMoonGlow=moonGlowTexture.rgb*glowAlpha*_MoonGlowColor.rgb*_MoonGlowIntensity;
                    }
                }
                float horizonFade = saturate(viewDir.y);//地平线附近为0,顶空为1
                float3 starsColor=0.0;
                float3 galaxyColor=0.0;
             
                if(_EnableStars>0.5)
                {
                    starsColor=SAMPLE_TEXTURECUBE(_StarsTex,sampler_StarsTex,normalize(i.starDirection)).rgb;
                    starsColor*=horizonFade*_StarIntensity*20.0;   // 迁移包中星星强度额外乘10
                    if(_EnableTwinkling>0.5)
                    {
                        float3 twinklingNoise=SAMPLE_TEXTURECUBE(_StarsTwinklingTex,sampler_StarsTwinklingTex,normalize(i.twinklingDirection)).rgb;
                        starsColor*=twinklingNoise;
                    }
                }

                if(_EnableGalaxy>0.5)
                {
                    galaxyColor=SAMPLE_TEXTURECUBE(_GalaxyTex,sampler_GalaxyTex,normalize(i.starDirection)).rgb;
                    galaxyColor*=horizonFade*_GalaxyIntensity * 5;
                }
             
                skyColor +=(starsColor + galaxyColor) * starsBehindMoon;
                skyColor+=finalMoonGlow;
                skyColor+=finalMoon;
                if (_EnableDithering > 0.5)
                {
                    skyColor += ScreenSpaceDither(i.positionCS.xy);                    
                }
                return half4(skyColor,1.0);
            }
            ENDHLSL
        }
    }
}