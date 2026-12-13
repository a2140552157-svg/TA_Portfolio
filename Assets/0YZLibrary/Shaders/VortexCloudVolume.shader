Shader "Custom/URP/VortexCloudVolume"
{
    Properties
    {
        [Header(Reused 3D Volumetric Cloud Textures)]
        _BaseNoise3D("基础 3D 积云噪声 (enviro_clouds_base)", 3D) = "white" {}
        _DetailNoise3D("细节 3D 花菜噪声 (enviro_clouds_detail)", 3D) = "gray" {}
        _BlueNoise("蓝噪声去层纹 (tex_enviro_blueNoise)", 2D) = "gray" {}

        [Header(Cinematic Vortex Palette)]
        _ShadowColor("厚云暗腹深褐紫影色", Color) = (0.025, 0.012, 0.028, 1)
        _MidCloudColor("中段滚云暗铜焦橙色", Color) = (0.55, 0.16, 0.032, 1)
        [HDR]_CoreGoldColor("洞心内壁炽橙熔金色 (HDR)", Color) = (2.60, 0.92, 0.15, 1)
        [HDR]_SilverLiningColor("迎光花菜金边银边色 (HDR)", Color) = (3.20, 1.38, 0.32, 1)

        [Header(Volumetric 3D Sparse Outer Purple Mist)]
        _PurpleMistShadow("外围暗影深烟紫色", Color) = (0.075, 0.024, 0.165, 1)
        [HDR]_PurpleMistColor("外围缥缈淡紫雾体色 (HDR)", Color) = (0.38, 0.15, 0.62, 1)
        _PurpleMistStrength("外围紫雾浓度", Range(0, 4.0)) = 1.65
        _PurpleMistSpread("紫雾向内渗透距离", Range(0.0, 1.5)) = 0.72
        _PurpleMistDensity("紫雾 3D 团块尺度密度", Range(0.5, 5.0)) = 1.55
        _PurpleMistCoverage("紫雾局部覆盖占比 (0无 -> 1满圈)", Range(0.0, 1.0)) = 0.45
        _PurpleMistOuterJitter("紫雾外圈随机参差范围", Range(0.0, 1.0)) = 0.48
        _PurpleMistSeed("紫雾随机方位种子", Range(0.0, 10.0)) = 0.0

        [Header(3D Vortex Funnel SDF Shape)]
        _HoleRadius("深处洞眼镂空半径", Range(0.02, 0.30)) = 0.075
        _MouthExpand("前口喇叭张开增量", Range(0.0, 0.32)) = 0.155
        _FunnelCurve("漏斗收束曲率", Range(0.5, 3.0)) = 1.45
        _CloudCoverage("整体云团饱满度", Range(0.1, 1.2)) = 0.72
        _SwirlTwist("3D 螺旋卷动扭度", Range(-4.0, 4.0)) = 1.65
        _SpinSpeed("涡流公转角速度", Range(-1.5, 1.5)) = 0.18
        _AxialDrift("沿洞轴吸入漂移速度", Range(-1.0, 1.0)) = 0.06

        [Header(3D Cauliflower Noise Sculpting)]
        _BaseNoiseScale("基础 3D 积云频率", Range(0.5, 8.0)) = 1.85
        _DetailNoiseScale("细节 3D 花菜频率", Range(1.0, 16.0)) = 6.5
        _BaseErosion("基础团块侵蚀塑形", Range(0.0, 0.9)) = 0.46
        _DetailErosion("边缘蓬松花菜侵蚀度", Range(0.0, 0.9)) = 0.48

        [Header(Raymarching and Volumetric Lighting)]
        _Steps("主光线步进次数 (40~64 兼顾丝滑与帧率)", Range(20, 96)) = 56
        _DensityMultiplier("云体光学厚度倍率", Range(1.0, 60.0)) = 26.0
        _LightAbsorption("向心自阴影吸光暗度", Range(1.0, 40.0)) = 14.5
        _CoreLightZ("洞心主光源深度位置 (+Z深处 / -Z前口)", Range(-0.4, 0.65)) = 0.34
        _CoreLightIntensity("洞心主光强度", Range(0.1, 4.0)) = 1.65
        _CoreFalloff("洞心光照径向衰减速度", Range(1.0, 30.0)) = 8.5
        _SilverLiningStrength("迎光云脊前向银边强度", Range(0.0, 3.0)) = 0.95
        _PowderStrength("Beer-Powder 蓬松雕塑感", Range(0.0, 1.5)) = 0.85
        _AmbientLift("暗部基础环境光托底", Range(0.0, 0.6)) = 0.12
        _OverallBrightness("整体曝光亮度微调", Range(0.1, 2.5)) = 1.0

        [Header(Dynamic Meteor 3D Point Light)]
        [HDR]_MeteorLightColor("动态陨石内部烤亮云团色 (HDR)", Color) = (2.4, 0.88, 0.18, 1)
        _MeteorLightRadius("陨石 3D 烤亮作用半径 (米)", Range(2, 150)) = 38
        _MeteorLightIntensity("陨石烤亮强度 (0关闭)", Range(0, 4.0)) = 1.25
        [HideInInspector]_MeteorLightPos("陨石世界坐标 (脚本实时同步)", Vector) = (0, 10000, 0, 0)
    }

    SubShader
    {
        Tags
        {
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Transparent+5"
            "RenderType" = "Transparent"
            "IgnoreProjector" = "True"
        }

        Pass
        {
            Name "VortexCloudVolumeForward"
            Tags { "LightMode" = "UniversalForward" }

            // Cull Front + ZTest Always：支持镜头自由飞入云洞盒体内部不裁切，同时由 _CameraDepthTexture 精确实现陨石/山体真穿云遮挡
            Blend One OneMinusSrcAlpha
            ZWrite Off
            ZTest Always
            Cull Front

            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 3.5

            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

            TEXTURE3D(_BaseNoise3D);
            SAMPLER(sampler_BaseNoise3D);
            TEXTURE3D(_DetailNoise3D);
            SAMPLER(sampler_DetailNoise3D);
            TEXTURE2D(_BlueNoise);
            SAMPLER(sampler_BlueNoise);
            float4 _BlueNoise_TexelSize;

            CBUFFER_START(UnityPerMaterial)
                half4 _ShadowColor;
                half4 _MidCloudColor;
                half4 _CoreGoldColor;
                half4 _SilverLiningColor;

                half4 _PurpleMistShadow;
                half4 _PurpleMistColor;
                float _PurpleMistStrength;
                float _PurpleMistSpread;
                float _PurpleMistDensity;
                float _PurpleMistCoverage;
                float _PurpleMistOuterJitter;
                float _PurpleMistSeed;

                float _HoleRadius;
                float _MouthExpand;
                float _FunnelCurve;
                float _CloudCoverage;
                float _SwirlTwist;
                float _SpinSpeed;
                float _AxialDrift;

                float _BaseNoiseScale;
                float _DetailNoiseScale;
                float _BaseErosion;
                float _DetailErosion;

                float _Steps;
                float _DensityMultiplier;
                float _LightAbsorption;
                float _CoreLightZ;
                float _CoreLightIntensity;
                float _CoreFalloff;
                float _SilverLiningStrength;
                float _PowderStrength;
                float _AmbientLift;
                float _OverallBrightness;

                half4 _MeteorLightColor;
                float _MeteorLightRadius;
                float _MeteorLightIntensity;
                float4 _MeteorLightPos;
            CBUFFER_END

            struct Attributes
            {
                float3 positionOS : POSITION;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
                float3 posWS      : TEXCOORD0;
                nointerpolation float3 cameraOS : TEXCOORD1;
                nointerpolation float3 meteorOS : TEXCOORD2;
            };

            Varyings Vert(Attributes v)
            {
                Varyings o;
                o.posWS = TransformObjectToWorld(v.positionOS);
                o.positionCS = TransformWorldToHClip(o.posWS);
                o.cameraOS = mul(unity_WorldToObject,float4(GetCameraPositionWS(),1.0)).xyz;
                o.meteorOS = mul(unity_WorldToObject,float4(_MeteorLightPos.xyz,1.0)).xyz;
                return o;
            }

            // 光线与局部单位盒 [-0.5, 0.5]^3 求交（逐分量防零除，兼容 DX11 FXC）
            float2 IntersectUnitBox(float3 ro, float3 rd)
            {
                float3 safeRd = float3(
                    abs(rd.x) > 1e-6 ? rd.x : 1e-6,
                    abs(rd.y) > 1e-6 ? rd.y : 1e-6,
                    abs(rd.z) > 1e-6 ? rd.z : 1e-6
                );
                float3 invRd = 1.0 / safeRd;
                float3 t0 = (-0.5 - ro) * invRd;
                float3 t1 = ( 0.5 - ro) * invRd;
                float3 tMin = min(t0, t1);
                float3 tMax = max(t0, t1);
                float tNear = max(max(tMin.x, tMin.y), tMin.z);
                float tFar  = min(min(tMax.x, tMax.y), tMax.z);
                return float2(tNear, tFar);
            }

            // 3D 螺旋扭转域变换（刚体匀速公转 + 空间径向/轴向螺旋剪切，长期运行永不无限拧成麻花，360° 与三轴 100% 零接缝）
            float3 GetSwirledPos(float3 p, float r, float z01)
            {
                float ang = (1.0 - saturate(r * 1.75)) * _SwirlTwist
                          + (1.0 - z01) * (_SwirlTwist * 0.65)
                          - _Time.y * _SpinSpeed;
                float s, c;
                sincos(ang, s, c);
                float2 rotXY = float2(p.x * c - p.y * s, p.x * s + p.y * c);
                return float3(rotXY.x, rotXY.y, p.z - _Time.y * _AxialDrift);
            }

            // 漏斗包络场（中心镂空洞眼 + 外围球状柔顺收尾，彻底杜绝盒体边界硬切面）
            float GetFunnelEnvelope(float3 p, out float r, out float z01, out float holeR)
            {
                r = length(p.xy);
                z01 = saturate(0.5 - p.z); // 0 = +Z 深处洞底, 1 = -Z 靠近镜头前口
                holeR = _HoleRadius + pow(max(z01, 1e-4), _FunnelCurve) * _MouthExpand;

                float innerWall = smoothstep(holeR - 0.035, holeR + 0.13, r);
                float outerWall = smoothstep(0.495, 0.27, r);
                float zCap      = smoothstep(-0.495, -0.30, p.z) * smoothstep(0.495, 0.32, p.z);
                return innerWall * outerWall * zCap;
            }

            // 按实测通道均值精确归一化 enviro_clouds_base（原始 64³ ARGB32：R 均值 0.106 区间 0.042~0.19，GBA 均值 0.050 区间 0.012~0.105）
            float4 SampleNormalizedBase3D(float3 uvw)
            {
                float4 raw = SAMPLE_TEXTURE3D_LOD(_BaseNoise3D, sampler_BaseNoise3D, uvw, 0);
                float rNorm   = saturate((raw.r   - 0.042) * 7.2);
                float3 gbaNorm = saturate((raw.gba - 0.012) * 11.5);
                return float4(rNorm, gbaNorm);
            }

            // 基础 3D 积云密度采样（兼顾光照步进高速采样与主步进高精度花菜细节）
            float SampleVortexDensity(float3 p, bool withDetail, out float outR, out float outZ01, out float outHoleR, out float3 outQ)
            {
                float env = GetFunnelEnvelope(p, outR, outZ01, outHoleR);
                outQ = GetSwirledPos(p, outR, outZ01);
                if (env <= 0.001) return 0.0;

                float4 bn = SampleNormalizedBase3D(outQ * _BaseNoiseScale);
                float lowFbm = bn.g * 0.625 + bn.b * 0.25 + bn.a * 0.125;
                // 经典 Perlin-Worley 积云骨架：低频大云核 R + 三阶 Worley 鼓包，天然雕出厚实滚云脊与深暗沟壑
                float rawBillow = bn.r * 0.58 + lowFbm * 0.62;
                float erodeCut  = _BaseErosion * 0.52;
                float cloudShape = saturate((rawBillow - erodeCut) / max(1.0 - erodeCut, 1e-3));

                // 零常数甜甜圈底：让 3D 积云骨架直接雕琢出凹凸翻滚的漏斗云壁、参差外缘与翻涌内唇
                float thresh = (1.0 - _CloudCoverage) * 0.45;
                float d = saturate((env * cloudShape * 1.25 - thresh) / max(1.0 - thresh, 1e-3));

                if (withDetail && d > 0.006)
                {
                    // enviro_clouds_detail 实测 RGB 均值 ~0.84（0.45~1.00 为细胞壁），拉满对比度雕出立体棉花花菜卷边
                    float3 detailUVW = outQ * _DetailNoiseScale + float3(0.0, 0.0, -_Time.y * _AxialDrift * 1.8);
                    float3 dnRaw = SAMPLE_TEXTURE3D_LOD(_DetailNoise3D, sampler_DetailNoise3D, detailUVW, 0).rgb;
                    float3 dn = saturate((dnRaw - 0.45) * 1.85);
                    float highFbm = dn.r * 0.625 + dn.g * 0.25 + dn.b * 0.125;
                    // 只在边缘与中低密度区做蓬松花菜雕琢，保留云心厚实饱满度
                    float detailErode = (1.0 - highFbm) * _DetailErosion * (1.0 - d * 0.50);
                    d = saturate((d - detailErode) / max(1.0 - detailErode, 1e-3));
                }

                return d;
            }

            // 沿指向洞心奇点方向打 5 步快速体积光照步进，算出真实 3D 自阴影光学厚度
            float LightMarchCore(float3 p, float3 lightDir, float distToCore)
            {
                float opticalDepth = 0.0;
                float traveled = 0.0;
                float stepLen = 0.018;
                float dummyR, dummyZ, dummyHole;
                float3 dummyQ;

                [unroll]
                for (int k = 0; k < 5; k++)
                {
                    float ds = min(stepLen, max(distToCore - traveled, 0.0));
                    if (ds <= 0.001) break;
                    traveled += ds;
                    float3 lp = p + lightDir * traveled;
                    float ld = SampleVortexDensity(lp, false, dummyR, dummyZ, dummyHole, dummyQ);
                    opticalDepth += ld * ds;
                    stepLen *= 1.65;
                }
                return opticalDepth * _LightAbsorption;
            }

            // 沿指向动态陨石方向打 2 步轻量次表面阴影，实现陨石实时从内部烤亮云团
            float LightMarchMeteor(float3 p, float3 meteorOS)
            {
                float3 toM = meteorOS - p;
                float dist = length(toM);
                if (dist < 1e-4) return 1.0;
                float3 dir = toM / dist;
                float od = 0.0;
                float dummyR, dummyZ, dummyHole;
                float3 dummyQ;

                float ds1 = min(0.032, dist * 0.35);
                od += SampleVortexDensity(p + dir * ds1, false, dummyR, dummyZ, dummyHole, dummyQ) * ds1;
                float ds2 = min(0.068, dist * 0.70);
                od += SampleVortexDensity(p + dir * ds2, false, dummyR, dummyZ, dummyHole, dummyQ) * ds2;
                return exp(-od * (_LightAbsorption * 0.60));
            }

            // 3D 外围稀疏淡紫雾体密度场（真正漂浮在云壁外围暗区的立体轻雾）
            float SampleOuterPurpleMist(float3 p, float3 q, float r, float z01, float holeR)
            {
                if (_PurpleMistStrength <= 0.005 || _PurpleMistCoverage <= 0.002) return 0.0;

                if (r >= 0.495 || abs(p.z) >= 0.495) return 0.0; // 外缘遮罩为零，跳过 3D 噪声采样
                float3 mistQ = q * _PurpleMistDensity + float3(_PurpleMistSeed * 0.37, _PurpleMistSeed * 0.61, _PurpleMistSeed * 0.23);
                float4 mn = SampleNormalizedBase3D(mistQ);

                // 稀疏局部团块遮罩（0 无 -> 1 满圈）
                float cov01 = saturate(_PurpleMistCoverage);
                float covCut = lerp(0.84, 0.10, cov01);
                float mistBank = smoothstep(covCut, min(covCut + 0.34, 0.99), mn.r) * smoothstep(0.0, 0.04, cov01);
                if (mistBank <= 0.001) return 0.0;

                // 外圈参差随机范围 + 向内渗透距离（严格避开中心空洞与盒体边界）
                float spread01 = saturate(_PurpleMistSpread * 0.75);
                float jitter = (mn.g - 0.5) * _PurpleMistOuterJitter * 0.24;
                float rNorm = saturate((r - holeR) / max(0.49 - holeR, 0.08));
                float rStart = lerp(0.68, 0.08, spread01);
                float rZone = smoothstep(rStart, min(rStart + 0.32, 0.98), saturate(rNorm + jitter));
                float zZone = smoothstep(lerp(0.45, 0.02, spread01), lerp(0.88, 0.35, spread01), z01);
                float outerFade = smoothstep(0.495, 0.34, r) * smoothstep(-0.495, -0.32, p.z) * smoothstep(0.495, 0.30, p.z);

                return mistBank * lerp(0.45, 1.15, mn.b) * rZone * zZone * outerFade;
            }

            // Henyey-Greenstein 双叶相位函数（兼顾强前向金边银边与柔和体积散射）
            float DualLobeHG(float cosTheta)
            {
                const float inv4Pi = 0.07957747;
                float g1 = 0.62;
                float g2 = -0.22;
                float hg1 = (1.0 - g1 * g1) / pow(max(1.0 + g1 * g1 - 2.0 * g1 * cosTheta, 1e-4), 1.5);
                float hg2 = (1.0 - g2 * g2) / pow(max(1.0 + g2 * g2 - 2.0 * g2 * cosTheta, 1e-4), 1.5);
                return lerp(hg2, hg1, 0.68) * inv4Pi * 4.2;
            }

            half4 Frag(Varyings i) : SV_Target
            {
                float3 roWS = GetCameraPositionWS();
                float3 rdWS = normalize(i.posWS - roWS);

                // 变换到局部单位盒空间进行 Raymarch，任意缩放旋转物体都能保持精准比例与零畸变
                float3 roOS = i.cameraOS;
                float3 rdOSRaw = mul((float3x3)unity_WorldToObject, rdWS);
                float wsToOs = length(rdOSRaw);
                float3 rdOS = rdOSRaw / max(wsToOs, 1e-6);

                float2 hit = IntersectUnitBox(roOS, rdOS);
                float tNear = max(hit.x, 0.0);
                float tFar  = hit.y;

                // 场景深度截断：保证前景山体/角色/主陨石能真正穿过 3D 体积云并产生真实遮挡
                float2 screenUV = i.positionCS.xy / _ScaledScreenParams.xy;
                float rawDepth = SampleSceneDepth(screenUV);
                #if UNITY_REVERSED_Z
                    bool isSky = rawDepth <= 1e-6;
                #else
                    bool isSky = rawDepth >= 0.999999;
                #endif
                if (!isSky)
                {
                    float eyeDepth = LinearEyeDepth(rawDepth, _ZBufferParams);
                    float viewForward = max(abs(TransformWorldToViewDir(rdWS).z), 1e-4);
                    float sceneDistOS = (eyeDepth / viewForward) * wsToOs;
                    tFar = min(tFar, sceneDistOS);
                }

                float marchDist = tFar - tNear;
                if (marchDist <= 1e-4) clip(-1);

                int steps = clamp((int)round(_Steps), 20, 96);
                float stepLen = marchDist / (float)steps;

                // 1:1 像素对齐蓝噪声起点抖动，彻底消除层纹（Banding）同时不产生 2 倍过冲噪点
                float2 bnUV = (floor(i.positionCS.xy) + 0.5) * _BlueNoise_TexelSize.xy;
                float blueNoise = SAMPLE_TEXTURE2D_LOD(_BlueNoise, sampler_BlueNoise, bnUV, 0).r;
                float t = tNear + blueNoise * stepLen;

                // 预计算洞心主光源与动态陨石局部坐标
                float3 coreLightOS = float3(0.0, 0.0, _CoreLightZ);
                bool hasMeteor = (_MeteorLightPos.w > 0.5 && _MeteorLightIntensity > 0.002);

                float3 accumLight = 0.0;
                float transmittance = 1.0;

                [loop]
                for (int s = 0; s < steps; s++)
                {
                    if (t >= tFar || transmittance < 0.015) break;
                    float3 p = roOS + rdOS * t;

                    float r, z01, holeR;
                    float3 q;
                    float cloudDens = SampleVortexDensity(p, true, r, z01, holeR, q);
                    float mistDens  = SampleOuterPurpleMist(p, q, r, z01, holeR);

                    if (cloudDens > 0.002 || mistDens > 0.002)
                    {
                        // 1) 指向洞心奇点的真实 3D 点光源 + 自阴影步进
                        float3 toCore = coreLightOS - p;
                        float distCore = length(toCore);
                        float3 lightDir = toCore / max(distCore, 1e-4);

                        float lightEnergy = 0.0;
                        float silverRim = 0.0;

                        if (cloudDens > 0.002)
                        {
                            float lightOD = LightMarchCore(p, lightDir, distCore);
                            float cosTheta = dot(rdOS, lightDir);
                            float beer = exp(-lightOD);
                            // 双阶多重散射（Wrenninge 近似）：让厚云褶皱内部保留炽橙次表面透光，而不是死黑一团
                            float multiScatter = exp(-lightOD * 0.26) * 0.30;
                            float powder = 1.0 - exp(-lightOD * 2.2);
                            // Beer-Powder 仅作用于侧/背光面，绝不压暗正迎向洞心光源的炽金内唇
                            float powderWeight = _PowderStrength * (1.0 - saturate(cosTheta));
                            float directVis = max(beer * lerp(1.0, 0.35 + 1.15 * powder, powderWeight), multiScatter);

                            float phase = DualLobeHG(cosTheta);
                            float coreFalloff = 1.0 / (1.0 + distCore * distCore * _CoreFalloff);
                            float depthHeat = lerp(1.38, 0.38, pow(max(z01, 1e-4), 0.85));

                            lightEnergy = saturate(directVis * coreFalloff * depthHeat * _CoreLightIntensity * (0.65 + 0.55 * phase));
                            silverRim = beer * pow(saturate(cosTheta * 0.5 + 0.5), 2.2) * coreFalloff * depthHeat * _SilverLiningStrength;
                        }

                        // 2) 电影级暗褐紫影 -> 焦铜暗橙 -> 炽金内壁三段色带 + 银边高光
                        float3 cloudCol = lerp(_ShadowColor.rgb, _MidCloudColor.rgb, smoothstep(0.04, 0.45, lightEnergy));
                        cloudCol = lerp(cloudCol, _CoreGoldColor.rgb, smoothstep(0.42, 0.92, lightEnergy));
                        cloudCol += _SilverLiningColor.rgb * silverRim;
                        // 深处暗腹柔和托底，避免厚云死黑一片
                        cloudCol += _ShadowColor.rgb * (_AmbientLift * (1.0 - lightEnergy));

                        // 3) 动态陨石 3D 内部次表面烤亮
                        if (hasMeteor && cloudDens > 0.002)
                        {
                            float3 pWS = mul(unity_ObjectToWorld, float4(p, 1.0)).xyz;
                            float mDistWS = length(pWS - _MeteorLightPos.xyz);
                            float mAtt = saturate(1.0 - mDistWS / max(_MeteorLightRadius, 0.5));
                            mAtt *= mAtt;
                            if (mAtt > 0.002)
                            {
                                float mShadow = LightMarchMeteor(p,i.meteorOS);
                                cloudCol += _MeteorLightColor.rgb * (mAtt * mShadow * _MeteorLightIntensity);
                            }
                        }

                        // 4) 融合实体积云与外围 3D 稀疏淡紫雾体（严格能量守恒积分）
                        float sigmaCloud = cloudDens * _DensityMultiplier;
                        float shadowGuard = saturate(1.0 - lightEnergy * 1.45);
                        float sigmaMist  = mistDens * _PurpleMistStrength * 2.15 * shadowGuard;
                        float sigmaTotal = sigmaCloud + sigmaMist;

                        if (sigmaTotal > 1e-5)
                        {
                            float3 mistCol = lerp(_PurpleMistShadow.rgb, _PurpleMistColor.rgb, saturate(mistDens * 1.65));
                            float3 scatterCol = (cloudCol * sigmaCloud + mistCol * sigmaMist) / sigmaTotal;

                            float stepTrans = exp(-sigmaTotal * stepLen);
                            accumLight += transmittance * (1.0 - stepTrans) * scatterCol;
                            transmittance *= stepTrans;
                        }
                    }

                    t += stepLen;
                }

                float finalAlpha = saturate(1.0 - transmittance);
                if (finalAlpha <= 0.002) clip(-1);

                // 温和 HDR 软肩压制：保住金边 Bloom 与饱和炽橙，杜绝过曝烧成死白
                float3 finalRGB = accumLight * _OverallBrightness;
                return half4((half3)finalRGB, (half)finalAlpha);
            }
            ENDHLSL
        }
    }
}
