Shader "Custom/URP/VortexCloudTunnel"
{
    Properties
    {
        [Header(Baked Procedural RGBA Cloud Maps)]
        _CloudWallTex("云墙大廓与预烘自阴影 (R廓 G厚 B向心光 A云絮)", 2D) = "white" {}
        _CloudFlowTex("四方无缝涡流细节 (R积云 G旋涡 B扭曲 A裂隙电纹)", 2D) = "gray" {}

        [Header(Cinematic Warm Storm Cloud Palette)]
        _OuterShadowColor("外围厚云暗褐烟黑底色", Color) = (0.024, 0.011, 0.018, 1)
        _MidCloudColor("中段涡流暗铜焦橙色", Color) = (0.40, 0.132, 0.034, 1)
        [HDR]_InnerGoldColor("洞口内壁炽橙熔金色 (HDR)", Color) = (1.45, 0.54, 0.10, 1)
        [HDR]_RimSilverLining("蓬松云簇暖金透射高光 (HDR)", Color) = (1.95, 0.86, 0.22, 1)

        [Header(Sparse Outer Ethereal Purple Mist)]
        _PurpleCloudColor("外围暗影烟紫底雾色", Color) = (0.072, 0.026, 0.150, 1)
        [HDR]_PurpleMistColor("外围缥缈淡紫雾体色 (HDR)", Color) = (0.34, 0.13, 0.54, 1)
        _PurpleMistStrength("紫雾浓淡强度 (雾体透明度与亮度)", Range(0, 3.0)) = 1.02
        _PurpleMistSpread("紫雾向内渗透距离 (越大越往洞心渗)", Range(0.0, 1.5)) = 0.72
        _PurpleMistDensity("紫雾团块分布密度 (自动取整防缝)", Range(1, 8)) = 2
        _PurpleMistCoverage("紫雾局部覆盖占比 (0无 -> 1满圈)", Range(0.0, 1.0)) = 0.48
        _PurpleMistOuterJitter("紫雾外圈随机范围 (参差内探与外扩)", Range(0.0, 1.0)) = 0.45
        _PurpleMistSeed("紫雾随机分布种子 (切换出现方位)", Range(0.0, 10.0)) = 0.0
        _PurpleMistSpeed("紫雾独立慢漂速度", Range(-1.5, 1.5)) = 0.08

        [Header(Fluffy Volumetric Cotton Cumulus)]
        _Fluffiness("云团蓬松柔化度 (越高越像松软棉花云)", Range(0.0, 1.5)) = 0.95
        _DetailScale("二级绵密云絮倍率 (自动取整防缝)", Range(1, 4)) = 2
        _BillowRelief("蓬松云包柔和起伏度", Range(0.1, 3.5)) = 1.15
        _NormalStep("向心法线采样步长", Range(0.01, 0.12)) = 0.048

        [Header(Swirl Flow and Soft Density Cutout)]
        _WallTileU("云墙圆周大廓重复数 (自动取整防缝)", Range(1, 6)) = 2
        _WallSwirl("云墙螺旋扭转度", Range(-2.0, 2.0)) = 0.45
        _WallSpinSpeed("云墙公转角速度", Range(-1.5, 1.5)) = 0.06
        _FlowTileU("积云主团块周向平铺", Range(1, 16)) = 5
        _FlowTileV("积云主团块径向平铺", Range(0.5, 8)) = 1.55
        _FlowSwirl("气流螺旋扭度", Range(-3.0, 3.0)) = 0.58
        _FlowSpinSpeed("细节气流卷动速度", Range(-2.0, 2.0)) = 0.14
        _RadialDrift("向心吸入/外推流速", Range(-1.5, 1.5)) = -0.09
        _WarpStrength("流动扭曲云壁强度", Range(0, 0.35)) = 0.085
        _EdgeErode("云缘棉花云团蓬松啃蚀度", Range(0, 0.8)) = 0.36
        _EdgeFeather("云缘宽幅柔化过渡度", Range(0.05, 0.85)) = 0.32

        [Header(Volumetric Fake Scattering and Exposure)]
        _OverallBrightness("整体曝光亮度微调", Range(0.1, 2.5)) = 0.96
        _Opacity("整体云墙浓度", Range(0, 2.0)) = 1.05
        _Absorption("Beer-Lambert 厚云吸光暗度", Range(0.2, 6.0)) = 2.35
        _CenterLitBoost("向心受光强度 (B通道+喉部主光)", Range(0, 2.5)) = 0.96
        _SilverLiningStrength("蓬松薄缘次表面透光强度", Range(0, 2.5)) = 0.62
        _DepthDarken("近景外圈压暗对比度", Range(0, 1.5)) = 0.62

        [Header(Subtle Inner Fire Embers)]
        [HDR]_CrackColor("内环暗缝零星炽火色 (HDR)", Color) = (2.4, 0.62, 0.08, 1)
        _CrackIntensity("零星火缝强度 (0关闭)", Range(0, 3.0)) = 0.15
        _CrackScale("火缝纹理尺度", Range(0.5, 6.0)) = 1.45
        _CrackThreshold("火缝稀疏裁剪阈值", Range(0.2, 0.95)) = 0.80

        [Header(Dynamic Meteor Point Light Linkage)]
        [HDR]_MeteorLightColor("动态陨石烤亮云壁颜色 (HDR)", Color) = (1.75, 0.68, 0.16, 1)
        _MeteorLightRadius("陨石烤亮作用半径", Range(2, 120)) = 55
        _MeteorLightIntensity("陨石烤亮强度 (0关闭)", Range(0, 4.0)) = 0.85
        [HideInInspector]_MeteorLightPos("陨石世界坐标 (脚本实时同步)", Vector) = (0, 10000, 0, 0)

        [Header(Sky Dome Far Clip Safety)]
        [Toggle]_ClampFarPlane("高空超大穹顶防远裁切面截断 (推荐开启)", Float) = 1
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Transparent-100"
            "RenderType" = "Transparent"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "VortexCloudTunnelForward"
            Tags { "LightMode" = "UniversalForward" }

            // 严格预乘遮蔽混合：厚实云心遮蔽后层，蓬松绵软的边缘半透明自然叠融，彻底去除硬纸片描边感
            Blend One OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 3.0

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            TEXTURE2D(_CloudWallTex);
            SAMPLER(sampler_CloudWallTex);
            TEXTURE2D(_CloudFlowTex);
            SAMPLER(sampler_CloudFlowTex);

            CBUFFER_START(UnityPerMaterial)
                half4 _OuterShadowColor;
                half4 _MidCloudColor;
                half4 _InnerGoldColor;
                half4 _RimSilverLining;

                half4 _PurpleCloudColor;
                half4 _PurpleMistColor;
                float _PurpleMistStrength;
                float _PurpleMistSpread;
                float _PurpleMistDensity;
                float _PurpleMistCoverage;
                float _PurpleMistOuterJitter;
                float _PurpleMistSeed;
                float _PurpleMistSpeed;

                float _Fluffiness;
                float _DetailScale;
                float _BillowRelief;
                float _NormalStep;

                float _WallTileU;
                float _WallSwirl;
                float _WallSpinSpeed;
                float _FlowTileU;
                float _FlowTileV;
                float _FlowSwirl;
                float _FlowSpinSpeed;
                float _RadialDrift;
                float _WarpStrength;
                float _EdgeErode;
                float _EdgeFeather;

                float _OverallBrightness;
                float _Opacity;
                float _Absorption;
                float _CenterLitBoost;
                float _SilverLiningStrength;
                float _DepthDarken;

                half4 _CrackColor;
                float _CrackIntensity;
                float _CrackScale;
                float _CrackThreshold;

                half4 _MeteorLightColor;
                float _MeteorLightRadius;
                float _MeteorLightIntensity;
                float4 _MeteorLightPos;
                float _ClampFarPlane;
            CBUFFER_END

            struct Attributes
            {
                float3 positionOS : POSITION;
                float2 uv         : TEXCOORD0; // x = 360°周向 [0..1], y = 0 洞口内缘 -> 1 外围云墙
                half4  color      : COLOR;     // r = 层深度(0最深/1最前), g = 层随机种子, b = 层权重
            };

            struct Varyings
            {
                float4 positionCS    : SV_POSITION;
                float4 uvWallFlow    : TEXCOORD0; // xy = 基准 wallUV, zw = 主积云 flowUV
                float4 uvDetailMist  : TEXCOORD1; // xy = 二级蓬松绵云 detailUV, zw = 超低频局部紫雾 mistUV
                float3 uvCrackMeteor : TEXCOORD2; // xy = 零星火缝 UV, z = 顶点预计算动态陨石烤亮衰减
                half3  layerCfg      : TEXCOORD3; // x = depth01, y = rawV, z = layerWeight
                nointerpolation float3 flowAndTime  : TEXCOORD4; // xy: toHoleDir*_NormalStep, z: _Time.y*3.2
                nointerpolation half4  layerPreA    : TEXCOORD5; // x: throatGlow, y: depthAtten, z: thicknessDepthScale, w: thinEdgeDepthScale
                nointerpolation half4  layerPreB    : TEXCOORD6; // x: fluffFeatherEnd, y: fluffPow, z: subsurfDepthScale, w: mistDepthMask
                nointerpolation half4  mistPreA     : TEXCOORD7; // x: covCutoff, y: covCutEnd, z: covEnable, w: mistVeilScale
                nointerpolation half4  mistPreB     : TEXCOORD8; // x: outerStart, y: outerFull, z: shadowSlope, w: haloOuterCutBase
            };

            Varyings Vert(Attributes v)
            {
                Varyings o;
                float3 posWS = TransformObjectToWorld(v.positionOS);
                o.positionCS = TransformWorldToHClip(posWS);
                if (_ClampFarPlane > 0.5 && o.positionCS.w > 0.0)
                {
                    // 仅钳制相机前方超出 FarClipPlane 的高空天穹顶点（1e-6 严格位于所有实景地形山体之后、天空盒之前）
                    #if UNITY_REVERSED_Z
                        o.positionCS.z = max(o.positionCS.z, 1e-6 * o.positionCS.w);
                    #else
                        o.positionCS.z = min(o.positionCS.z, 0.999999 * o.positionCS.w);
                    #endif
                }

                float depth01 = (float)v.color.r;
                float seed    = (float)v.color.g;
                float u       = v.uv.x;
                float rawV    = v.uv.y;
                float t       = _Time.y;

                // 角动量守恒差速：深处内圈涡眼转得更快，前景外圈厚云转得沉稳缓慢
                float speedScale = lerp(1.55, 0.50, depth01);

                // 强制整数周向平铺，确保主云壁、主积云、二级蓬松云簇、紫雾团块与火缝 360° 全部零接缝
                float wallTileU   = max(round(_WallTileU), 1.0);
                float flowTileU   = max(round(_FlowTileU), 1.0);
                float detailMul   = max(round(_DetailScale), 1.0);
                float detailTileU = flowTileU * detailMul;
                float crackTileU  = max(round(flowTileU * _CrackScale), 1.0);

                float wallU = u * wallTileU + (1.0 - rawV) * _WallSwirl - t * (_WallSpinSpeed * speedScale) + seed;
                float flowU = u * flowTileU + (1.0 - rawV) * _FlowSwirl - t * (_FlowSpinSpeed * speedScale) + seed * 1.73;
                float flowV = rawV * _FlowTileV + t * (_RadialDrift * speedScale) + seed * 0.61;

                // 二级绵密棉花云簇坐标：稍快于大云团独立翻滚，在云缘和大云面上雕出蓬松毛绒感
                float detailU = u * detailTileU + (1.0 - rawV) * (_FlowSwirl * detailMul * 0.85) - t * (_FlowSpinSpeed * speedScale * 1.25) + seed * 3.17;
                float detailV = rawV * (_FlowTileV * detailMul) + t * (_RadialDrift * speedScale * 1.20) + seed * 1.91;

                // 局部慢漂紫雾坐标：周向密度自动取整防缝，支持用种子自由切换雾团方位
                float mistTileU = max(round(_PurpleMistDensity), 1.0);
                float mistU = u * mistTileU + (1.0 - rawV) * (_WallSwirl * 0.65) - t * (_PurpleMistSpeed * lerp(1.1, 0.6, depth01)) + seed * 0.42 + _PurpleMistSeed * 0.37;
                float mistV = rawV * (0.45 + 0.18 * mistTileU) + t * (_RadialDrift * 0.22) + seed * 0.31 + _PurpleMistSeed * 0.61;

                float crackU = u * crackTileU + (1.0 - rawV) * (_FlowSwirl * _CrackScale) - t * (_FlowSpinSpeed * speedScale * _CrackScale) + seed * 2.13;
                float crackV = flowV * _CrackScale;

                // 顶点计算动态陨石点光距离衰减
                float meteorBounce = 0.0;
                if (_MeteorLightPos.w > 0.5 && _MeteorLightIntensity > 0.001)
                {
                    float dist = length(posWS - _MeteorLightPos.xyz);
                    float att  = saturate(1.0 - dist / max(_MeteorLightRadius, 0.5));
                    meteorBounce = att * att * _MeteorLightIntensity;
                }

                o.uvWallFlow    = float4(wallU, rawV, flowU, flowV);
                o.uvDetailMist  = float4(detailU, detailV, mistU, mistV);
                o.uvCrackMeteor = float3(crackU, crackV, meteorBounce);
                o.layerCfg      = half3((half)depth01, (half)rawV, v.color.b);

                // 同层网格所有顶点共享同一 depth01 与 uniform，全套 pow/normalize/smoothstep 常量迁至顶点（nointerpolation）
                float2 toHoleOffset = normalize(float2(_FlowSwirl, -max(_FlowTileV, 0.25))) * _NormalStep;
                o.flowAndTime       = float3(toHoleOffset, t * 3.2);

                half d01H        = (half)depth01;
                half throatGlow  = pow(max(1.0h - d01H, 1e-4h), 1.45h);
                half depthAtten  = lerp(1.10h, max(0.24h, 1.0h - (half)_DepthDarken * 0.66h), pow(max(d01H, 1e-4h), 0.80h));
                o.layerPreA      = half4(throatGlow, depthAtten, lerp(0.52h, 1.32h, d01H), lerp(0.68h, 0.16h, d01H));

                half fluffAmtT   = clamp((half)_Fluffiness, 0.0h, 1.5h) * 0.667h;
                half featherW    = max((half)_EdgeFeather, 0.06h) * lerp(0.60h, 1.50h, fluffAmtT);
                half spreadDepth = saturate((half)_PurpleMistSpread * 0.80h);
                half depthStart  = lerp(0.52h, 0.02h, spreadDepth);
                half depthFull   = lerp(0.92h, 0.38h, spreadDepth);
                o.layerPreB      = half4(
                    0.08h + featherW,
                    lerp(0.88h, 1.32h, fluffAmtT),
                    (half)_SilverLiningStrength * lerp(1.15h, 0.32h, d01H),
                    smoothstep(depthStart, depthFull, d01H)
                );

                half spread01  = saturate((half)_PurpleMistSpread * 0.75h);
                half cov01     = saturate((half)_PurpleMistCoverage);
                half covCutoff = lerp(0.92h, 0.06h, cov01);
                o.mistPreA     = half4(covCutoff, min(covCutoff + 0.34h, 0.995h), smoothstep(0.0h, 0.04h, cov01), 0.42h * saturate((half)_PurpleMistStrength * 0.42h));
                o.mistPreB     = half4(lerp(0.76h, 0.06h, spread01), lerp(0.96h, 0.40h, spread01), lerp(1.60h, 0.82h, spread01), 0.72h - (half)_PurpleMistOuterJitter * 0.14h);
                return o;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                half rawV        = i.layerCfg.y;
                half layerWeight = i.layerCfg.z;
                half meteorLit   = (half)i.uvCrackMeteor.z;

                // 1) 主积云流场 + 二级细绵花菜云簇（缓存 flowOff 供 4 处复用）
                float2 flowUV   = i.uvWallFlow.zw;
                half4 flow      = SAMPLE_TEXTURE2D(_CloudFlowTex, sampler_CloudFlowTex, flowUV);
                float2 flowOff  = float2((float)flow.b - 0.5, (float)flow.g - 0.5);
                half4 detailFlw = SAMPLE_TEXTURE2D(_CloudFlowTex, sampler_CloudFlowTex, i.uvDetailMist.xy + flowOff * 0.14);

                // 2) 云墙宏观体积图（水平 Repeat 零缝，垂直 Clamp 防底顶串边）
                float warp = _WarpStrength * (0.45 + 0.55 * (float)rawV);
                float2 wallUV = float2(
                    i.uvWallFlow.x + flowOff.x * warp + flowOff.y * (warp * 0.30),
                    saturate(i.uvWallFlow.y + flowOff.x * (warp * 0.50))
                );
                // R=轮廓, G=宽渐变体积厚度(去硬边核心!), B=预烘向心光照, A=高频云絮
                half4 wall = SAMPLE_TEXTURE2D(_CloudWallTex, sampler_CloudWallTex, wallUV);

                // 3) 1-tap 向心方向导数采样（复用顶点预计算的 toHoleDir * _NormalStep，零每像素 normalize）
                half4 flowIn     = SAMPLE_TEXTURE2D(_CloudFlowTex, sampler_CloudFlowTex, flowUV + i.flowAndTime.xy);

                // 5) 核心“云心严实无空隙 + 云缘蓬松棉花羽化”体积密度场
                half multiPuff  = flow.r * 0.54h + detailFlw.r * 0.28h + wall.a * 0.18h;
                half softWisp   = flow.g * 0.45h + wall.a * 0.55h;
                half baseVol    = saturate(wall.g * 1.18h);
                half coreSolid  = smoothstep(0.36h, 0.62h, baseVol);
                half edgeBand   = 1.0h - coreSolid;

                half fluffField = baseVol * lerp(lerp(0.60h, 1.36h, multiPuff), 1.0h, coreSolid)
                                + (multiPuff - 0.38h) * (half)_EdgeErode * smoothstep(0.01h, 0.50h, baseVol) * edgeBand;

                half softEdge   = smoothstep(0.08h, i.layerPreB.x, fluffField);
                // 仅云缘保留蓬松棉花滚落曲线，云腹由 coreSolid 保底严实遮蔽（零空隙、不漏天空盒）
                softEdge        = pow(max(softEdge, 1e-4h), i.layerPreB.y);
                half cloudMask  = max(softEdge, coreSolid);

                // 外圈 80%~100% 才柔和消融，保证中段厚云密实饱满
                half outerEdge  = smoothstep(1.0h, 0.80h, rawV + (softWisp - 0.5h) * 0.14h);
                cloudMask      *= outerEdge * layerWeight;

                // 4) 外围稀疏淡紫雾体遮罩（关闭时 uniform 分支直接跳过 mistFlow 纹理采样与整段遮罩计算）
                half softMistShape = 0.0h;
                half outerZone     = 0.0h;
                half outerMistVeil = 0.0h;
                [branch] if (_PurpleMistStrength > 0.0001 && _PurpleMistCoverage > 0.0001)
                {
                    half4 mistFlow = SAMPLE_TEXTURE2D(_CloudFlowTex, sampler_CloudFlowTex, i.uvDetailMist.zw + flowOff * 0.08);
                    half mistBank  = smoothstep(i.mistPreA.x, i.mistPreA.y, mistFlow.b) * i.mistPreA.z;
                    softMistShape  = mistBank * lerp(0.55h, 1.18h, mistFlow.g * 0.42h + wall.a * 0.58h);

                    half radialJitter = ((mistFlow.b - 0.5h) * 0.68h + (mistFlow.g - 0.5h) * 0.32h) * (half)_PurpleMistOuterJitter;
                    half jitteredV    = saturate(rawV + radialJitter * 0.55h);
                    outerZone         = smoothstep(i.mistPreB.x, i.mistPreB.y, jitteredV) * i.layerPreB.w;

                    half haloOuterCut = saturate(i.mistPreB.w + radialJitter * 0.25h);
                    half mistHaloFade = smoothstep(1.0h, haloOuterCut, rawV) * smoothstep(0.04h, 0.38h, baseVol);
                    outerMistVeil     = saturate(softMistShape * outerZone * mistHaloFade * layerWeight) * i.mistPreA.w;
                }

                half combinedMask  = max(cloudMask, outerMistVeil);
                clip(combinedMask - 0.005h);

                // 6) 真实云体 Beer-Powder 光学散射（复用 radialSlope 省去重复差值乘）
                half curSmoothH    = flow.r * 0.65h + flow.b * 0.35h;
                half inSmoothH     = flowIn.r * 0.65h + flowIn.b * 0.35h;
                half radialSlope   = (curSmoothH - inSmoothH) * (half)_BillowRelief;
                half inwardFacing  = saturate(radialSlope * 1.10h + 0.52h) * lerp(0.86h, 1.14h, detailFlw.r);
                half selfShadow    = saturate(1.0h - max(-radialSlope, 0.0h) * 0.95h);

                // 真实局部光学厚度随 cloudMask 与蓬松云簇平滑衰减
                half localDensity  = saturate(baseVol * (0.45h + 0.55h * multiPuff) * (0.35h + 0.65h * cloudMask));
                half thickness     = saturate(localDensity * i.layerPreA.z * (0.42h + 0.58h * rawV));
                half transmittance = (half)exp(-(float)thickness * _Absorption);
                half powderSoft    = 1.0h - (half)exp(-(float)thickness * 2.4);
                half volumeScatter = transmittance * lerp(0.65h, 1.35h, powderSoft * 0.55h + multiPuff * 0.45h);

                half radialFalloff = pow(max(1.0h - rawV, 1e-4h), 1.65h);
                half softBakedLit  = pow(max(saturate(wall.b), 1e-4h), 1.15h) * lerp(0.84h, 1.16h, detailFlw.r);
                half thinEdgeLit   = (1.0h - cloudMask) * radialFalloff * i.layerPreA.w;

                half directLight   = (softBakedLit * (half)_CenterLitBoost + i.layerPreA.x * radialFalloff * 0.52h + thinEdgeLit * 0.55h)
                                   * lerp(0.50h, 1.22h, inwardFacing)
                                   * lerp(0.60h, 1.0h, selfShadow);
                half lightTerm     = saturate((directLight + volumeScatter * 0.34h * lerp(0.72h, 1.18h, inwardFacing)) * i.layerPreA.y);

                // 7) 电影级暖风暴云主体色带：暗褐烟黑 -> 丰满焦铜暗橙 -> 饱和炽金内壁
                half3 cloudCol = lerp(_OuterShadowColor.rgb, _MidCloudColor.rgb, smoothstep(0.06h, 0.52h, lightTerm));
                cloudCol       = lerp(cloudCol, _InnerGoldColor.rgb, smoothstep(0.48h, 0.94h, lightTerm));

                // 8) 蓬松云簇次表面暖金透光
                half puffSubsurf = pow(max(inwardFacing, 1e-4h), 1.55h)
                                 * smoothstep(0.76h, 0.12h, rawV)
                                 * lerp(0.45h, 1.15h, multiPuff)
                                 * (softBakedLit * 0.65h + volumeScatter * 0.55h)
                                 * smoothstep(0.02h, 0.55h, cloudMask);
                half subsurfGlow = puffSubsurf * i.layerPreB.z;
                cloudCol        += _RimSilverLining.rgb * subsurfGlow;

                // 9) 外围局部淡淡紫雾萦绕
                if (_PurpleMistStrength > 0.005 && _PurpleMistCoverage > 0.001)
                {
                    half shadowGuard = saturate(1.0h - lightTerm * i.mistPreB.z);
                    half fogDensity  = saturate(softMistShape * outerZone * shadowGuard * (half)_PurpleMistStrength * 0.66h);
                    half3 mistTint   = lerp(_PurpleCloudColor.rgb, _PurpleMistColor.rgb, smoothstep(0.22h, 0.85h, softMistShape));

                    cloudCol  = lerp(cloudCol, max(cloudCol * 0.78h, mistTint), fogDensity * 0.72h);
                    cloudCol += _PurpleMistColor.rgb * (fogDensity * 0.28h);

                    half mistOnly = saturate((outerMistVeil - cloudMask) / max(combinedMask, 1e-3h));
                    cloudCol      = lerp(cloudCol, mistTint * 0.94h, mistOnly);
                }

                // 10) 动态陨石实时烤亮（顺着蓬松云簇柔和浸润亮开）
                if (meteorLit > 0.002h)
                {
                    half puffCatch = lerp(0.40h, 1.22h, inwardFacing * 0.50h + multiPuff * 0.50h) * (0.40h + 0.60h * softBakedLit);
                    cloudCol += _MeteorLightColor.rgb * (meteorLit * puffCatch);
                }

                // 11) 内中环极稀疏零星炽火缝隙
                if (_CrackIntensity > 0.005)
                {
                    float2 crackUV = i.uvCrackMeteor.xy + flowOff * 0.30;
                    half rawCrack  = SAMPLE_TEXTURE2D(_CloudFlowTex, sampler_CloudFlowTex, crackUV).a;
                    half pulse     = 0.55h + 0.45h * (half)sin(i.flowAndTime.z + (float)flow.b * 8.0);
                    half innerRing = smoothstep(0.08h, 0.26h, rawV) * smoothstep(0.68h, 0.28h, rawV);
                    half zoneMask  = smoothstep((half)_CrackThreshold, (half)_CrackThreshold + 0.16h, flow.b * wall.a * 1.45h);
                    half crackGlow = rawCrack * zoneMask * pulse * (half)_CrackIntensity * innerRing * cloudMask;
                    cloudCol      += _CrackColor.rgb * crackGlow;
                }

                // 12) 整体曝光微调 + 严格预乘输出
                cloudCol *= (half)_OverallBrightness;
                half finalAlpha = saturate(combinedMask * (half)_Opacity);
                return half4(cloudCol * finalAlpha, finalAlpha);
            }
            ENDHLSL
        }
    }
}
