using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

public class CloudExerRendererFeatureV3 : ScriptableRendererFeature
{
    public struct SuperstormTelemetry
    {
        public bool valid;
        public Vector3 eyeWorldCenter;
        public float stormRadius;
        public float effectiveEyeRadiusRatio;
        public float eyeOpenAmount;
    }

    public static SuperstormTelemetry ActiveSuperstormTelemetry { get; private set; }

    public struct SkyMeteorCompositeState
    {
        public bool active;
        public Vector3 worldCenter;
        public float worldRadius;
        public float cloudOcclusionStrength;
        public float glowWrapStrength;
        public float aerialHazeStrength;
        public bool frontOnlyMode;
        public Vector2 frontPlaneDirXZ;
        public float frontCutoffRatio;
        public float frontFeatherRatio;
    }

    public static SkyMeteorCompositeState ActiveSkyMeteor { get; private set; }
    private static UnityEngine.Object activeSkyMeteorOwner;

    public static void SetSkyMeteorComposite(UnityEngine.Object owner, SkyMeteorCompositeState state)
    {
        if (owner == null) return;
        activeSkyMeteorOwner = owner;
        ActiveSkyMeteor = state;
    }

    public static void ClearSkyMeteorComposite(UnityEngine.Object owner)
    {
        if (owner != null && activeSkyMeteorOwner != null && !ReferenceEquals(activeSkyMeteorOwner, owner))
        {
            return;
        }
        activeSkyMeteorOwner = null;
        ActiveSkyMeteor = default;
    }

    public static RenderTexture ActiveCloudTexture{get;private set;}
    public static Camera ActiveCloudCamera{get;private set;}
    private static int activeCloudFrame = -1;
    //“给我一个相机，我尝试把这个相机这一帧对应的最终云纹理拿出来。”
    public static bool TryGetActiveCloudTexture(Camera camera,out RenderTexture texture)
    {
        texture = null;
        if(camera == null || camera != ActiveCloudCamera || activeCloudFrame != Time.frameCount) 
            return false;
        if(ActiveCloudTexture == null || !ActiveCloudTexture.IsCreated()) 
            return false;
        texture = ActiveCloudTexture;
        return true;
    }
    [Serializable]
    public class Settings
    {
        [Header("着色器")]
        [InspectorName("云射线步进 Shader")]
        public Shader raymarchShader;
        [InspectorName("深度 Shader")]
        public Shader depthShader;
        [InspectorName("云混合 Shader")]
        public Shader blendShader;
        [InspectorName("云时间重投影 Shader")]
        public Shader reprojectShader;
        [InspectorName("天气图 Shader")]
        public Shader weatherMapShader;

        
        [Header("云影 / 水面太阳遮挡")]
        public bool cloudShadowEnabled = true;
        [InspectorName("云影着色器")] public Shader cloudShadowShader;
        [HideInInspector] public Light cloudShadowSun;
        [InspectorName("跟随相机覆盖")] public bool cloudShadowFollowCamera = true;
        [InspectorName("固定覆盖中心XZ")] public Vector2 cloudShadowCenter;
        [InspectorName("水面基准高度")] public float cloudShadowHeight = 0f;
        [InspectorName("覆盖完整边长"),Min(1f)] public float cloudShadowSize = 4000f;
        [InspectorName("纹理分辨率"),Range(64,1024)] public int cloudShadowResolution = 256;
        [InspectorName("路径采样次数"),Range(16,128)] public int cloudShadowSteps = 64;
        [InspectorName("分帧切片数（1全绘 4=每帧1/4）"),Range(1,8),Tooltip("Play 模式下把云影图按行分成 N 份，每帧仅渲染 1/N 行并在拼齐后双缓冲无撕裂切换，消除帧时间毛刺。")]
        public int cloudShadowSlices = 4;
        [InspectorName("云影强度"),Range(0f,1f)] public float cloudShadowStrength = 1f;
        [InspectorName("边缘淡出比例"),Range(0.01f,0.49f)] public float cloudShadowEdgeFade = 0.1f;
        [InspectorName("水面显示云影调试图")] public bool cloudShadowDebug;

        [Header("3D 噪声纹理")]
        [InspectorName("基础 3D 噪声")]
        public Texture3D baseNoise;
        [InspectorName("细节 3D 噪声")]
        public Texture3D detailNoise;
        [InspectorName("卷曲噪声")]
        public Texture2D curlNoise;
        [InspectorName("云底偏移噪声")]
        public Texture2D bottomsOffsetNoise;
        [InspectorName("蓝噪声")]
        public Texture2D blueNoise;
        [InspectorName("自定义天气图")]
        public Texture customWeatherMap;

        [Header("云层")]
        [InspectorName("云底高度"), Tooltip("普通云云底高度（米）。在超级风暴开启「启用风暴独立云底高度」后，修改此值不会影响风暴云。")]
        public float bottomCloudHeight=2000f;
        [InspectorName("云顶高度")]
        public float topCloudHeight=8000f;
        [InspectorName("星球半径 / 世界尺度")]
        public float cloudWorldScale=5000000f;
        [InspectorName("最大渲染距离")]
        public float maxRenderDistance=70000f;
        [InspectorName("降采样倍数")]
        [Range(1,6)] public int downsampling=4;
        [InspectorName("主射线步进次数")]
        [Range(32,256)] public int primarySteps=128;
        [InspectorName("LOD 距离")]
        [Range(0f,1f)] public float lodDistance=0.25f;

        [Header("覆盖率 / 云类型")]
        [InspectorName("云覆盖率")]
        [Range(-1f,1f)] public float coverage=0.4f;
        [InspectorName("Worley 频率 1")]
        public float worleyFreq1=12f;
        [InspectorName("Worley 频率 2")]
        public float worleyFreq2=48f;
        [InspectorName("覆盖率扩张")]
        [Range(0f,1f)] public float dilateCoverage=0.75f;
        [InspectorName("云类型扩张")]
        [Range(0f,1f)] public float dilateType=0f;
        [InspectorName("云类型修正")]
        [Range(0f,1f)] public float cloudTypeModifier=0.901f;
        [InspectorName("云类型塑形强度")]
        [Range(0f,1f)] public float cloudTypeShaping=0.595f;
        [InspectorName("纵向形状范围")]
        [Range(0f,2f)] public float rampShape=0.85f;
        [InspectorName("天气图位置偏移")]
        public Vector2 weatherLocationOffset=new Vector2(0.8f,0f);

        [Header("噪声参数")]
        [InspectorName("基础噪声缩放")]
        public float baseNoiseUV=48f;
        [InspectorName("细节噪声缩放")]
        public float detailNoiseUV=24f;
        [InspectorName("基础噪声缩放倍率")]
        [Range(0f,2f)] public float baseNoiseUVMultiplier=0.89f;
        [InspectorName("细节噪声缩放倍率")]
        [Range(0f,2f)] public float detailNoiseUVMultiplier=1.12f;
        [InspectorName("基础噪声强度")]
        [Range(0f,1f)] public float baseNoiseMultiplier=1.1f;
        [InspectorName("细节噪声强度")]
        [Range(0f,1f)] public float detailNoiseMultiplier=1f;
        [InspectorName("基础侵蚀强度")]
        [Range(0f,1f)] public float baseErosionIntensity=0.067f;
        [InspectorName("细节侵蚀强度")]
        [Range(0f,1f)] public float detailErosionIntensity=0.2f;
        [InspectorName("卷曲强度")]
        [Range(0f,1f)] public float curlIntensity=0.757f;

        [Header("云形状")]
        [InspectorName("云底形状")]
        [Range(-1f,1f)] public float bottomShape=-0.1f;
        [InspectorName("云中部形状")]
        [Range(-2f,2f)] public float midShape=-1.48f;
        [InspectorName("云顶部形状")]
        [Range(-5f,1f)] public float topShape=-4.35f;
        [InspectorName("顶部附加云层")]
        [Range(-1f,1f)] public float topLayer=0f;

        [Header("高耸积雨云塑形")]
        [InspectorName("高耸塔云塑形强度")]
        [Range(0f,1.5f)] public float cumulonimbusTowerStrength=0.85f;
        [InspectorName("纵向花菜拉伸系数")]
        [Range(0.35f,1.5f)] public float verticalNoiseStretch=0.68f;
        [InspectorName("云顶蘑菇冠外展")]
        [Range(0f,1f)] public float anvilSpread=0.38f;
        [InspectorName("Beer-Powder 雕塑体块感")]
        [Range(0f,1.5f)] public float powderStrength=0.65f;

        [Header("密度")]
        [InspectorName("云密度")]
        [Range(0f,2f)] public float density=1f;
        [InspectorName("密度平滑度")]
        [Range(0f,2f)] public float densitySmoothness=1.25f;

        [Header("光照")]
        [InspectorName("太阳 / 方向光")]
        public Light directionalLight;
        [InspectorName("直射光颜色")]
        public Color directLightColor=Color.white;
        [InspectorName("环境光颜色")]
        public Color ambientColor=new Color(0.55f,0.6f,0.7f,1f);
        [InspectorName("云整体颜色倍率")]
        public Color cloudTint=Color.white;
        [InspectorName("周边普通云黑紫压暗强度")]
        [Range(0f,1f)] public float darkPurpleCloudStrength=0.90f;
        [InspectorName("周边厚云深黑蓝紫色")]
        public Color darkPurpleCoreColor=new Color(0.12f,0.09f,0.22f,1f);
        [InspectorName("周边薄雾边缘淡紫色")]
        public Color darkPurpleMistColor=new Color(0.66f,0.44f,0.92f,1f);
        [InspectorName("周边厚云受光立体提亮")]
        [Range(0f,3f)] public float darkPurpleReliefBoost=1.25f;
        [InspectorName("周边薄云紫边扩展范围")]
        [Range(0.05f,1f)] public float darkPurpleMistWidth=0.58f;
        [InspectorName("周边薄云淡紫混合强度")]
        [Range(0f,1.5f)] public float darkPurpleMistIntensity=0.95f;
        [InspectorName("周边近景云饱和度（近饱）"), Tooltip("仅在风暴存在期间生效，越大近处普通云颜色越浓烈饱和。")]
        [Range(0.5f,2.5f)] public float darkPurpleNearSaturation=1.38f;
        [InspectorName("周边远景云饱和度（远淡）"), Tooltip("仅在风暴存在期间生效，越小远景普通云退饱和越明显。")]
        [Range(0f,1.5f)] public float darkPurpleFarSaturation=0.55f;
        [InspectorName("周边近景暗底倍率（近深）"), Tooltip("仅在风暴存在期间生效，越小近处普通云暗部越深邃厚重。")]
        [Range(0.2f,2f)] public float darkPurpleNearDarkness=0.76f;
        [InspectorName("周边远景虚化强度（远虚）"), Tooltip("仅在风暴存在期间生效，越大远景普通云边缘越柔和朦胧。")]
        [Range(0f,1f)] public float darkPurpleFarSoftness=0.42f;
        [InspectorName("周边云近实起始半径倍率"), Tooltip("以风暴含外裙带半径的倍数作为“近实近饱”起点（默认 0.92）。")]
        [Range(0.4f,1.8f)] public float darkPurpleNearStartRatio=0.92f;
        [InspectorName("周边云近实远虚最远距离（米）"), Tooltip("周边普通云完成向远淡远虚过渡的距离（米）。")]
        [Min(10000f)] public float darkPurpleDepthFarDistance=96000f;
        [InspectorName("环境光强度")]
        [Range(0f,2f)] public float ambientLightIntensity=1f;
        [InspectorName("散射强度")]
        [Range(0f,10f)] public float scatteringIntensity=5.05f;
        [InspectorName("银边强度")]
        [Range(0f,10f)] public float silverLiningIntensity=1.42f;
        
        [InspectorName("边缘高光强度")]
        [Range(0f,5f)] public float edgeHighlightStrength=0f;
        [InspectorName("银边扩散范围")]
        [Range(0f,2f)] public float silverLiningSpread=0.5f;
        [InspectorName("光照步进修正")]
        [Range(0f,0.25f)] public float lightStepModifier=0.011f;
        [InspectorName("吸收强度")]
        [Range(0f,1f)] public float absorption=0.61f;
        [InspectorName("消光系数")]
        [Range(0.0001f,0.1f)] public float extinction=0.02f;
        [InspectorName("多重散射强度")]
        [Range(0f,1f)] public float multiScatterStrength=0.541f;
        [InspectorName("多重散射衰减")]
        [Range(0f,1f)] public float multiScatterFalloff=0.201f;
        [InspectorName("最低环境光")]
        [Range(0f,0.5f)] public float ambientFloor=0.19f;
        [InspectorName("曝光")]
        [Range(0f,2f)] public float exposure=0.53f;
        [InspectorName("大气颜色饱和距离")]
        public float atmosphereColorSaturateDistance=25000f;
        [InspectorName("太阳时间")]
        [Range(0f,1f)] public float solarTime=0.5f;

        [Header("风")]
        [InspectorName("风向")]
        public Vector2 windDirection=new Vector2(1f,0f);
        [InspectorName("风速")]
        public float windSpeed=1f;
        [InspectorName("高度风切强度")]
        [Range(0f,5000f)] public float windShearStrength=1000f;
        [InspectorName("云风向 X 修正")]
        [Range(-1f,1f)] public float cloudWindDirectionXModifier=1f;
        [InspectorName("云风向 Y 修正")]
        [Range(-1f,1f)] public float cloudWindDirectionYModifier=1f;
        [InspectorName("风速倍率")]
        [Range(-0.1f,0.1f)] public float windSpeedModifier=0.05f;
        [InspectorName("云向上运动")]
        [Range(0f,0.1f)] public float windUpwards=0.025f;
        [InspectorName("云移动速度")]
        [Range(0f,1f)] public float cloudTravelSpeed=0.01f;
        [InspectorName("云世界偏移")]
        public Vector3 cloudScrollOffset=Vector3.zero;

        [Header("渲染")]
        [InspectorName("启用深度混合")]
        public bool depthBlending=false;
        [InspectorName("启用深度测试")]
        public bool depthTest=true;
        [InspectorName("启用云底变化噪声")]
        public bool variableBottomNoise=false;
        [InspectorName("蓝噪声强度")]
        [Range(0f,2f)] public float blueNoiseIntensity=1f;
        [InspectorName("时间重投影裁剪范围")]
        [Range(0f,10f)] public float reprojectionBlendTime=2f;
        [InspectorName("渲染插入阶段")]
        public RenderPassEvent renderPassEvent=RenderPassEvent.BeforeRenderingTransparents;
        [InspectorName("复用全分辨率不透明颜色")]
        [Tooltip("仅用于颜色副本生成后、云合成前没有其他颜色写入的 Renderer。")]
        public bool compositeFromOpaqueTexture;
        [InspectorName("云缓冲使用半精度")]
        public bool halfPrecisionCloudBuffers;
        [InspectorName("2×2 时序分帧步进（Horizon Slide 40）")]
        [Tooltip("每帧仅步进 1/4 像素并按 2×2 子像素循环偏移，由重投影拼回完整云分辨率，大幅降低 Raymarch 耗时。")]
        public bool temporalSubpixel2x2 = true;
        [InspectorName("在 Scene 视图渲染")]
        public bool renderSceneView=true;
    }

    public struct SuperstormSceneOverride
    {
        public bool active;
        public Vector2 centerXZ;
        public bool overrideRadius;
        public float radius;
        public bool overrideBlendFactor;
        public float blendFactor;
    }

    public static SuperstormSceneOverride ActiveSuperstormOverride;

    /// <summary>
    /// 过场/爆发序列对超级风暴涡眼的非破坏性实时脉冲覆盖（绝不修改 Renderer Feature 资产）。
    /// </summary>
    public struct SuperstormCinematicPulse
    {
        public bool active;
        public object owner;
        public float eyeOpenAmount;
        public float eyeRadiusBoost;
        public float glowIntensityAdd;
        public float glowColorBlend;
        public Color breachGlowColor;
        public Color breachCoreColor;

        // 切场后（Stage-2）非破坏性风暴几何覆写（仅当启用时生效，绝不改脏全局资产、不影响 3.05s 前构图）
        public float radiusMultiplier;
        public Vector2 centerOffsetXZ;
        public bool alignCenterToSkyDir;
        public Vector3 alignOriginWS;
        public Vector3 alignSkyDir;
        public float bottomHeightOffset;
        public float funnelDroopAdd;
        public bool overrideOuterSkirtSpread;
        public float outerSkirtSpread;
        public float stage2SeamlessBlend;
        public float stage2EdgeErosion;
        public float stage2HeightMerge;
        public bool skipNormalClouds;
    }

    public static SuperstormCinematicPulse ActiveSuperstormPulse;

    public static void SetSuperstormPulse(object owner, SuperstormCinematicPulse pulse)
    {
        pulse.owner = owner;
        ActiveSuperstormPulse = pulse;
    }

    public static void ClearSuperstormPulse(object owner)
    {
        if (ActiveSuperstormPulse.active && (owner == null || ReferenceEquals(ActiveSuperstormPulse.owner, owner)))
        {
            ActiveSuperstormPulse = default;
        }
    }

    [Serializable]
    public class SuperstormSettings
    {
        [Header("总控与位置规模（Horizon Forbidden West GDC 2022 架构）")]
        [InspectorName("启用超级风暴")]
        public bool enabled = true;
        [InspectorName("风暴中心世界 XZ")]
        public Vector2 centerXZ = new Vector2(-11500f, -3200f);
        [InspectorName("风暴外半径（米）"), Range(2000f, 60000f)]
        public float radius = 22000f;
        [InspectorName("风暴成型度（爆炸前：0 晴空 → 1 完整风暴）"), Range(0f, 1f)]
        public float blendFactor = 1f;
        [InspectorName("启用爆炸后独立成型度")]
        public bool useBreachBlendFactor = true;
        [InspectorName("风暴成型度（爆炸后 / 破云期）"), Range(0f, 1f), Tooltip("破云开洞时自动从“爆炸前成型度”平滑过渡到此值；可把爆炸前拉高、爆炸后调低，Edit Mode 拖时间轴和 Play 模式均实时生效。")]
        public float breachBlendFactor = 0.55f;
        [InspectorName("风暴云覆盖率"), Range(-0.6f, 0.6f), Tooltip("独立调节超级风暴自身云覆盖率（0 为默认，正值更浓密饱满，负值更稀疏通透；与普通云覆盖率完全解耦）。")]
        public float coverageOffset = 0f;
        [InspectorName("启用风暴独立云底高度"), Tooltip("开启后超级风暴使用下方独立的云底高度，与普通云云底高度完全解耦。")]
        public bool overrideBottomCloudHeight = true;
        [InspectorName("风暴云底高度（米）"), Tooltip("独立控制超级风暴云底高度（米），普通云仍使用上方「云层 -> 云底高度」。")]
        public float stormBottomCloudHeight = 8000f;
        [InspectorName("风暴最小主步进数（0 跟随普通云）"), Range(0, 160)]
        public int minPrimarySteps = 80;
        [InspectorName("风暴最大降采样倍数（1全清 2高清 0跟随普通云）"), Range(0, 4)]
        public int maxDownsampling = 2;

        [Header("中气旋与漏斗塑形（Slides 50–57, 72）")]
        [InspectorName("涡眼凹碗半径比例"), Range(0.05f, 0.85f)]
        public float eyeRadiusRatio = 0.16f;
        [InspectorName("中气旋云底悬垂下压（米）"), Range(0f, 6000f)]
        public float funnelDroop = 2800f;
        [InspectorName("顶部翻转剖面砧状云强度"), Range(0f, 1.5f)]
        public float anvilStrength = 0.9f;
        [InspectorName("云底撕裂卷须度（Bottom Type）"), Range(0f, 1f)]
        public float bottomRaggedness = 0.72f;
        [InspectorName("底部螺旋旋臂对比度"), Range(0f, 1f)]
        public float spiralArmContrast = 0.78f;
        [Header("螺旋云带缝隙")]
        [InspectorName("内圈缝隙宽度"), Range(0f, 1f), Tooltip("靠近涡眼的云带间隙，值越大缝越宽。")]
        public float innerSpiralGapWidth = 0.28f;
        [InspectorName("外圈缝隙宽度"), Range(0f, 1f), Tooltip("靠近云裙的云带间隙，值越大缝越宽。")]
        public float outerSpiralGapWidth = 0.43f;
        [InspectorName("云带断续度"), Range(0f, 1f), Tooltip("值越大，云带的间距越不规则，厚云瓣填住的缝隙越多。")]
        public float spiralIrregularity = 0.74f;
        [InspectorName("云块破碎度"), Range(0f, 1f), Tooltip("值越小，云瓣越大、云缘侵蚀越浅。1 为原来的云块细节。")]
        public float cloudBreakup = 0.42f;

        [Header("外圈云裙")]
        [InspectorName("外缘云量"), Range(0f, 2f), Tooltip("值越大，风暴外缘的云量越多。0 为原有外缘。")]
        public float outerCloudAmount = 0.55f;
        [InspectorName("外缘羽化云量"), Range(0f, 2f), Tooltip("单独控制风暴最外圈散逸云絮的丰沛程度，越大边缘云越厚实丰富。")]
        public float outerSkirtAmount = 1.15f;
        [InspectorName("外缘扩散范围"), Range(0f, 1.5f), Tooltip("控制风暴外圈云裙与螺旋羽翼向外延伸的距离。")]
        public float outerSkirtSpread = 0.65f;
        [InspectorName("周围云联动强度"), Range(0f,1f), Tooltip("周围普通云跟随风暴外环转动的速度比例。0 关闭联动。")]
        public float surroundingCloudRotation = 0.18f;
        [InspectorName("周围云联动半径"), Range(1.6f,3.2f), Tooltip("联动影响范围，以风暴半径的倍数表示。")]
        public float surroundingCloudRadius = 2.35f;

        [Header("6 环差速漩涡与时序稳定（Slides 61–69, 109）")]
        [InspectorName("整体旋涡转速"), Range(-3f, 3f)]
        public float rotationSpeed = 0.36f;
        [InspectorName("云带差速强度"), Range(0f,1f), Tooltip("0 让云体按最外环转速公转，1 让云团、云带和云纹完整跟随六环差速。")]
        public float bandDifferential = 1f;
        [InspectorName("向心流速（米/秒）"), Range(0f,600f), Tooltip("值越大，云带和云纹向涡眼流动越快。0 停止向心运动。")]
        public float inwardFlowSpeed = 180f;
        [InspectorName("上升对流翻滚速度"), Range(0f, 1200f)]
        public float upwardConvection = 220f;
        [InspectorName("静态环剪切扭转 RingSkew（不拧麻花）"), Range(0f, 4f)]
        public float ringSkewStrength = 1.15f;
        [InspectorName("内环 0~3 角速度倍率")]
        public Vector4 innerRingSpeeds = new Vector4(3.2f, 2.2f, 1.5f, 1.0f);
        [InspectorName("外环 4~5 角速度倍率")]
        public Vector2 outerRingSpeeds = new Vector2(0.64f, 0.36f);
        [InspectorName("PS5 双环重叠平滑（关=PS4 抖动省算力）")]
        public bool smoothRingBlending = true;
        [InspectorName("启用旋涡重投影运动矢量（消 Pixel Soup）")]
        public bool enableMotionVectors = true;

        [Header("暗化压重与零步进核心内发光（Slides 77–85）")]
        [InspectorName("风暴区光学厚度加密暗化"), Range(0f, 5f)]
        public float attenuationBoost = 2.6f;
        [InspectorName("风暴底环境光高度范围"), Range(0.05f, 1f)]
        public float ambientBoostHeight = 0.48f;
        [InspectorName("风暴底环境光强度"), Range(0f, 2.5f)]
        public float ambientBoostStrength = 0.85f;
        [InspectorName("风暴底环境色调")]
        public Color undersideAmbientTint = new Color(0.06f, 0.02f, 0.14f, 1f);
        [InspectorName("外圈过渡紫调")]
        public Color outerPurpleTint = new Color(0.32f, 0.08f, 0.62f, 1f);
        [InspectorName("风暴暗云压黑强度"), Range(0f, 1f)]
        public float stormBodyDarkness = 0.90f;
        [InspectorName("风暴云脊立体对比"), Range(0.5f, 3f)]
        public float stormRidgeContrast = 1.65f;
        [InspectorName("发光紫调过渡强度"), Range(0f, 1f)]
        public float radialColorGradient = 0.92f;
        [InspectorName("涡眼外圈发光色"), ColorUsage(false, true)]
        public Color glowColor = new Color(1.75f, 0.14f, 3.85f, 1f);
        [InspectorName("涡眼热核高光色"), ColorUsage(false, true)]
        public Color glowCoreColor = new Color(3.85f, 2.35f, 4.80f, 1f);
        [InspectorName("核心内发光总强度"), Range(0f, 15f)]
        public float glowIntensity = 5.6f;
        [InspectorName("内发光影响球半径比例"), Range(0.15f, 1.15f)]
        public float glowRadiusRatio = 0.62f;
        [InspectorName("核心光源高度比例（0底~1顶）"), Range(0.05f, 0.9f)]
        public float glowHeight01 = 0.44f;
        [InspectorName("核心发光径向衰减指数"), Range(1f, 14f)]
        public float glowFalloffPower = 3.2f;
        [InspectorName("局部精细密度伪遮挡倍率"), Range(0.5f, 12f)]
        public float pseudoAttenuationScale = 3.8f;

        [Header("破云洞心虚拟灯发光（云壁内部照明与炽金卷边）")]
        [InspectorName("启用破云洞心虚拟灯")]
        public bool breachLightEnabled = true;
        [InspectorName("破云虚拟灯总强度"), Range(0f, 12f), Tooltip("控制破云洞心虚拟点光源照亮四周云壁内部的整体亮度（仅破云开洞期生效，不影响常态紫旋涡）。")]
        public float breachLightIntensity = 3.2f;
        [InspectorName("破云灯照射半径比例"), Range(0.25f, 2.5f), Tooltip("相对风暴半径的照射范围，越大越能把外圈云壁内部照透。")]
        public float breachLightRadiusRatio = 1.28f;
        [InspectorName("破云灯高度比例（0底~1顶）"), Range(0.05f, 0.95f), Tooltip("虚拟灯在云层中的高度位置，约 0.35~0.50 可同时打亮中下层与高空 4 圈云台。")]
        public float breachLightHeight01 = 0.42f;
        [InspectorName("破云灯水平偏移（XZ 半径比）"), Tooltip("默认 (0,0) 正对洞心陨石；偏移可模拟偏心太阳/火球照亮一侧云壁。")]
        public Vector2 breachLightOffsetXZ = Vector2.zero;
        [InspectorName("迎光炽金卷边强度"), Range(0f, 6f), Tooltip("面向洞心虚拟灯的云卷边缘爆发的炽热金边强度。")]
        public float breachRimIntensity = 2.6f;
        [InspectorName("内壁通透散射强度"), Range(0f, 3f), Tooltip("暖橙光穿透厚云内部向深层云壁扩散的多重散射强度。")]
        public float breachInnerScatter = 1.15f;
        [InspectorName("朝心自阴影厚度"), Range(0.5f, 12f), Tooltip("越大则背向洞心的云肚压暗越利落、迎光金边对比越立体。")]
        public float breachLightShadowDensity = 4.5f;
        [InspectorName("使用破云专属橙红配色")]
        public bool useBreachLightPalette = true;
        [InspectorName("破云云壁主橙红色"), ColorUsage(false, true), Tooltip("破云期云壁内部照明与中层云浪的主色（默认偏浓郁炽橙红，可随时自由改色）。")]
        public Color breachWallColor = new Color(3.45f, 0.62f, 0.035f, 1f);
        [InspectorName("破云迎光炽金卷边色"), ColorUsage(false, true), Tooltip("面向洞心虚拟灯的最亮卷边高光色（默认炽热熔金，防止高曝光洗成惨白）。")]
        public Color breachRimColor = new Color(4.60f, 1.75f, 0.18f, 1f);
        [InspectorName("破云外圈深焦红褐色"), Tooltip("破云外缘发光衰减与暗部云肚的深焦红褐底色，与主橙红色形成同色系浓郁层次。")]
        public Color breachDeepOuterColor = new Color(0.58f, 0.14f, 0.04f, 1f);
        [InspectorName("破云云体暖褐染色强度"), Range(0f, 1f), Tooltip("控制破云期暗部云肚向深焦红褐靠拢的强度（0 保留原暗紫底色，0.6~0.85 最接近崩铁橙红暗褐质感）。")]
        public float breachBodyWarmBlend = 0.72f;
        [InspectorName("破云顶环亮黄高光强度"), Range(0f, 10f), Tooltip("专门点亮破云最上面一圈螺旋云边的高对比度亮黄高光，拉开明暗层次。")]
        public float breachTopRimIntensity = 3.8f;
        [InspectorName("破云顶环亮黄高光色"), ColorUsage(false, true), Tooltip("破云最上面一圈螺旋边的高光色（HDR，默认高饱和明黄，压低蓝通道避免过曝发白）。")]
        public Color breachTopRimColor = new Color(6.20f, 4.20f, 0.14f, 1f);

        [Header("云内随机闪电（Slides 88–91）")]
        [InspectorName("启用云内闪电")]
        public bool lightningEnabled = true;
        [InspectorName("闪电触发频率（次/秒）"), Range(0.05f, 4f)]
        public float lightningFrequency = 0.75f;
        [InspectorName("闪电强度"), Range(0f, 20f)]
        public float lightningIntensity = 6.5f;
        [InspectorName("单次闪电照亮半径比例"), Range(0.1f, 0.75f)]
        public float lightningRadiusRatio = 0.30f;
        [InspectorName("闪电生成最小半径比例"), Range(0.05f, 1.5f)]
        public float lightningSpawnMinRadiusRatio = 0.25f;
        [InspectorName("闪电生成最大半径比例"), Range(0.15f, 1.8f)]
        public float lightningSpawnMaxRadiusRatio = 1.05f;

        [Header("风暴独立基础光照覆盖（与普通云彻底解耦）")]
        [InspectorName("启用风暴独立基础光照")]
        [Tooltip("开启后，超级风暴激活时自动使用下方独立基础光照参数，彻底隔离普通云调参，两边互不误伤。")]
        public bool overrideBaseLighting = true;
        [InspectorName("风暴散射强度"), Range(0f, 10f)]
        public float stormScatteringIntensity = 8.34f;
        [InspectorName("风暴银边强度"), Range(0f, 10f)]
        public float stormSilverLiningIntensity = 3.74f;
        [InspectorName("风暴边缘高光强度"), Range(0f, 5f)]
        public float stormEdgeHighlightStrength = 3.77f;
        [InspectorName("风暴银边扩散范围"), Range(0f, 2f)]
        public float stormSilverLiningSpread = 0.244f;
        [InspectorName("风暴光照步进修正"), Range(0f, 0.25f)]
        public float stormLightStepModifier = 0.0359f;
        [InspectorName("风暴吸收强度"), Range(0f, 1f)]
        public float stormAbsorption = 0.052f;
        [InspectorName("风暴消光系数"), Range(0.0001f, 0.1f)]
        public float stormExtinction = 0.0191f;
        [InspectorName("风暴多重散射强度"), Range(0f, 1f)]
        public float stormMultiScatterStrength = 1f;
        [InspectorName("风暴多重散射衰减"), Range(0f, 1f)]
        public float stormMultiScatterFalloff = 0.231f;
        [InspectorName("风暴最低环境光"), Range(0f, 0.5f)]
        public float stormAmbientFloor = 0f;
        [InspectorName("风暴曝光"), Range(0f, 2f)]
        public float stormExposure = 0.76f;
        [InspectorName("风暴环境光强度"), Range(0f, 2f)]
        public float stormAmbientLightIntensity = 0.673f;
        [InspectorName("风暴 Beer-Powder 体块感"), Range(0f, 1.5f)]
        public float stormPowderStrength = 1.073f;
    }

    [InspectorName("正常云参数")]
    public Settings settings=new Settings();
    [InspectorName("超级风暴参数（Horizon GDC 2022）")]
    public SuperstormSettings superstorm=new SuperstormSettings();
    private CloudPass pass;

    public override void Create()
    {
        if(settings==null) settings=new Settings();
        if(superstorm==null) superstorm=new SuperstormSettings();
        RenderPipelineManager.beginCameraRendering -= ResetCloudShadow;
        RenderPipelineManager.beginCameraRendering += ResetCloudShadow;
        if(pass==null) pass=new CloudPass(settings,superstorm);
        else pass.SetSuperstormSettings(superstorm);
        pass.renderPassEvent=settings.renderPassEvent;
    }

    public override void AddRenderPasses(ScriptableRenderer renderer,ref RenderingData renderingData)
    {
        Camera cam=renderingData.cameraData.camera;
        if(cam==null||cam.cameraType==CameraType.Preview) return;
        if(cam.cameraType==CameraType.SceneView&&!settings.renderSceneView) return;
        pass.Setup(renderer);
        renderer.EnqueuePass(pass);
    }

    private void ResetCloudShadow(ScriptableRenderContext context,Camera camera)
    {
        Shader.SetGlobalFloat("_CloudShadowEnabled",0f);
        Shader.SetGlobalFloat("_CloudShadowDebug",0f);
        Shader.SetGlobalVector("_CloudStormFogProtect",Vector4.zero);
    }

    protected override void Dispose(bool disposing)
    {
        RenderPipelineManager.beginCameraRendering-=ResetCloudShadow;
        pass?.Dispose();
        pass=null;
        ActiveCloudTexture=null;
        ActiveCloudCamera=null;
        activeCloudFrame = -1;
        ActiveSuperstormTelemetry = default;
        ActiveSkyMeteor = default;
        activeSkyMeteorOwner = null;
    }
    private class CloudPass : ScriptableRenderPass
    {
        private readonly Settings settings;
        private readonly bool supportsHalfCloudData, supportsFloatCloudData;
        private SuperstormSettings superstorm;
        private ScriptableRenderer renderer;
        private Material raymarchMat;
        private Material depthMat;
        private Material blendMat;
        private Material reprojectMat;
        private Material weatherMapMat;
        private Material cloudShadowMat;
        private int windFrame = -1;
        private float superstormSwirlTime;
        private float superstormDeltaSwirlTime;
        private Vector4 superstormFlow; // x 累计向心距离，y 当前帧向心距离，z 云带差速强度
        private static readonly int SuperstormFlowId = Shader.PropertyToID("_SuperstormFlow");
        private Vector4 superstormOuterFlow; // x 周围云转角，y 本帧转角，z 半径倍数，w 启用
        private static readonly int SuperstormOuterFlowId = Shader.PropertyToID("_SuperstormOuterFlow");
        private float lightningCooldown = 0.6f;
        private float lightningAge = 10f;
        private float lightningDuration = 0.25f;
        private float lightningActiveIntensity;
        private Vector3 lightningOffsetNormalized = new Vector3(0.28f, 0.28f, 0.12f);
        private Vector4 currentProjectionExtents;
        private Matrix4x4 currentCameraTransform;
        private Vector4 cachedWeatherParametersA, cachedWeatherParametersB;
        private Vector3 cachedWeatherWind;
        private Material cachedWeatherMaterial;
        private bool weatherMapReady, weatherMapUsesSampleWind;
        private static readonly Vector2Int[] SubpixelOffsets =
        {
            new Vector2Int(0, 0),
            new Vector2Int(1, 1),
            new Vector2Int(1, 0),
            new Vector2Int(0, 1)
        };
        private class CameraResources
        {
            public RenderTexture cloudBuffer;
            public RenderTexture cloudShadowBuffer;
            public RenderTexture cloudShadowWorkBuffer;
            public bool cloudShadowReady;
            public int cloudShadowSliceIndex;
            public int cloudShadowActiveSliceCount;
            public Vector4 cloudShadowPublishedRegion;
            public Vector3 cloudShadowPublishedSunDir;
            public Vector4 cloudShadowPendingRegion;
            public Vector4 cloudShadowPendingSphereCenter;
            public Vector3 cloudShadowPendingSunDir;
            public Vector3 cloudShadowPendingWorldOffset;
            public RenderTexture downsampledDepth;
            public RenderTexture blendBuffer;
            public RenderTexture[] historyBuffers=new RenderTexture[2];
            public float cloudDistanceScale;
            public bool useSubpixel;
            public int historyWidth;
            public int historyHeight;
            public int historyIndex;
            public Matrix4x4 previousViewProjection;
            public bool firstFrame=true;
            public int frame;
            public int lastFrameUsed;
            public Vector4 projectionParameters, projectionExtents;
            public bool projectionReady;
        }

        private readonly Dictionary<int,CameraResources> cameraResources=new Dictionary<int,CameraResources>();
        private RenderTexture weatherMap;
        private Vector3 cloudAnim;
        private Vector3 weatherAnim;

        public CloudPass(Settings settings,SuperstormSettings superstorm)
        {
            this.settings=settings;
            supportsHalfCloudData = SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.ARGBHalf);
            supportsFloatCloudData = SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.ARGBFloat);
            this.superstorm=superstorm;
            ConfigureInput(ScriptableRenderPassInput.Depth);
        }

        public void SetSuperstormSettings(SuperstormSettings s)
        {
            superstorm = s;
        }

        private bool IsSuperstormActive()
        {
            return superstorm != null && superstorm.enabled && GetEffectiveSuperstormBlend() > 0.001f;
        }

        private float GetStormLightingBlend()
        {
            if (!IsSuperstormActive() || superstorm == null || !superstorm.overrideBaseLighting)
                return 0f;
            return Mathf.Clamp01(GetEffectiveSuperstormBlend() / 0.35f);
        }

        private Vector2 GetEffectiveSuperstormCenterXZ()
        {
            if (ActiveSuperstormPulse.active && ActiveSuperstormPulse.alignCenterToSkyDir && ActiveSuperstormPulse.alignSkyDir.sqrMagnitude > 1e-4f)
            {
                // 将巨型陨石的天空视线方向精准投射到风暴洞口中下层平面，使风暴圆环与陨石严格同心对齐
                GetEffectiveSuperstormHeightBounds(settings.bottomCloudHeight, settings.topCloudHeight, out float stormBottom, out float stormTop);
                float anchorY = stormBottom + Mathf.Max(1f, stormTop - stormBottom) * 0.16f;
                Vector3 dir = ActiveSuperstormPulse.alignSkyDir.normalized;
                float deltaY = Mathf.Max(anchorY - ActiveSuperstormPulse.alignOriginWS.y, 1000f);
                float dirY = Mathf.Max(dir.y, 0.20f);
                Vector2 alignedXZ = new Vector2(
                    ActiveSuperstormPulse.alignOriginWS.x + (dir.x / dirY) * deltaY,
                    ActiveSuperstormPulse.alignOriginWS.z + (dir.z / dirY) * deltaY);
                return alignedXZ + ActiveSuperstormPulse.centerOffsetXZ;
            }
            Vector2 baseCenter = ActiveSuperstormOverride.active
                ? ActiveSuperstormOverride.centerXZ
                : (superstorm != null ? superstorm.centerXZ : Vector2.zero);
            if (ActiveSuperstormPulse.active && ActiveSuperstormPulse.centerOffsetXZ.sqrMagnitude > 0.001f)
            {
                baseCenter += ActiveSuperstormPulse.centerOffsetXZ;
            }
            return baseCenter;
        }

        private float GetEffectiveSuperstormRadius()
        {
            float baseRadius = (ActiveSuperstormOverride.active && ActiveSuperstormOverride.overrideRadius)
                ? Mathf.Max(ActiveSuperstormOverride.radius, 500f)
                : (superstorm != null ? Mathf.Max(superstorm.radius, 500f) : 22000f);
            if (ActiveSuperstormPulse.active && ActiveSuperstormPulse.radiusMultiplier > 0.01f)
            {
                baseRadius = Mathf.Max(baseRadius * ActiveSuperstormPulse.radiusMultiplier, 500f);
            }
            return baseRadius;
        }

        private float GetEffectiveSuperstormBlend()
        {
            if (ActiveSuperstormOverride.active && ActiveSuperstormOverride.overrideBlendFactor)
                return Mathf.Clamp01(ActiveSuperstormOverride.blendFactor);
            if (superstorm == null) return 0f;
            float preBlend = Mathf.Clamp01(superstorm.blendFactor);
            if (superstorm.useBreachBlendFactor && ActiveSuperstormPulse.active)
            {
                float breachT = Mathf.Clamp01(Mathf.Max(ActiveSuperstormPulse.eyeOpenAmount, ActiveSuperstormPulse.glowColorBlend));
                if (breachT > 0.001f)
                {
                    return Mathf.Lerp(preBlend, Mathf.Clamp01(superstorm.breachBlendFactor), breachT);
                }
            }
            return preBlend;
        }

        private float GetEffectiveOuterSkirtSpread()
        {
            if (ActiveSuperstormPulse.active && ActiveSuperstormPulse.overrideOuterSkirtSpread)
                return Mathf.Clamp(ActiveSuperstormPulse.outerSkirtSpread, 0f, 1.5f);
            return superstorm != null ? Mathf.Clamp(superstorm.outerSkirtSpread, 0f, 1.5f) : 0.65f;
        }

        private float GetEffectiveSuperstormMaxRNorm()
        {
            float baseMaxR = 1.25f + GetEffectiveOuterSkirtSpread() * 0.55f;
            if (ActiveSuperstormPulse.active && ActiveSuperstormPulse.stage2SeamlessBlend > 0.001f)
            {
                float seamless = Mathf.Clamp01(ActiveSuperstormPulse.stage2SeamlessBlend);
                // 为外沿多频噪声撕裂预留充裕凹凸缓冲带，避免在 rNorm=1.25 被一刀切出正圆硬边
                return Mathf.Lerp(baseMaxR, Mathf.Max(baseMaxR, 1.72f), seamless);
            }
            return baseMaxR;
        }

        private Vector4 GetSuperstormSeamlessParams()
        {
            float seamless = ActiveSuperstormPulse.active ? Mathf.Clamp01(ActiveSuperstormPulse.stage2SeamlessBlend) : 0f;
            float erosion = ActiveSuperstormPulse.active && seamless > 0.001f
                ? Mathf.Clamp(ActiveSuperstormPulse.stage2EdgeErosion, 0f, 1.6f)
                : 0f;
            float heightMerge = ActiveSuperstormPulse.active && seamless > 0.001f
                ? Mathf.Clamp01(ActiveSuperstormPulse.stage2HeightMerge)
                : 0f;
            // w=1.0 开启全局外沿白边压制修复，仅影响边缘银边过曝与过渡带漏白
            return new Vector4(seamless, erosion, heightMerge, 1f);
        }

        private int GetEffectiveDownsampling()
        {
            int ds = Mathf.Max(1, settings.downsampling);
            if (IsSuperstormActive() && superstorm.maxDownsampling > 0)
                ds = Mathf.Min(ds, Mathf.Max(1, superstorm.maxDownsampling));
            return ds;
        }

        public void Setup(ScriptableRenderer renderer)
        {
            this.renderer=renderer;
        }

        public override void OnCameraSetup(CommandBuffer cmd,ref RenderingData renderingData)
        {
#if UNITY_2022_3_OR_NEWER
            ConfigureTarget(renderer.cameraColorTargetHandle);
#else
            ConfigureTarget(renderer.cameraColorTarget);
#endif
        }

        public override void Execute(ScriptableRenderContext context,ref RenderingData renderingData)
        {
            if(settings.raymarchShader==null||settings.depthShader==null||settings.blendShader==null||settings.reprojectShader==null) return;
            Camera cam=renderingData.cameraData.camera;
            if(cam==null) return;
            EnsureMaterials();
            if(windFrame != Time.frameCount) { UpdateWind(); windFrame = Time.frameCount; }
            UpdateWeatherMap();
            bool useOpaqueTexture = false;
#if UNITY_2022_3_OR_NEWER
            CameraData cameraData = renderingData.cameraData;
            useOpaqueTexture = settings.compositeFromOpaqueTexture && renderPassEvent == RenderPassEvent.BeforeRenderingTransparents
                && (cameraData.cameraType == CameraType.Game || cameraData.isSceneViewCamera) && cameraData.renderType == CameraRenderType.Base && cameraData.resolveFinalTarget
                && cameraData.requiresOpaqueTexture && cameraData.isDefaultViewport && !cameraData.xr.enabled && !cameraData.cameraTargetDescriptor.useDynamicScale
                && UniversalRenderPipeline.asset?.opaqueDownsampling == Downsampling.None && !BurstImpactOverrideState.HasActiveSpaceCollapse; // 空间扭曲可能在 CopyColor 后先改写相机颜色。
#endif
            CameraResources resources=GetCameraResources(cam,renderingData,useOpaqueTexture);
            Vector4 projectionParameters = new Vector4(cam.fieldOfView,cam.aspect,cam.orthographicSize,cam.orthographic ? 1f : 0f);
            if(!resources.projectionReady || !resources.projectionParameters.Equals(projectionParameters))
            {
                resources.projectionExtents = GetProjectionExtents(cam);
                resources.projectionParameters = projectionParameters; resources.projectionReady = true;
            }
            currentProjectionExtents = resources.projectionExtents;
            currentCameraTransform = Matrix4x4.TRS(cam.transform.position,cam.transform.rotation,Vector3.one); // 本相机的多个阶段使用同一结果
            CommandBuffer cmd=CommandBufferPool.Get("Cloud Exer");
            #if UNITY_2022_3_OR_NEWER
                        RenderTargetIdentifier cameraColorTarget=renderer.cameraColorTargetHandle.nameID;
            #else
                        RenderTargetIdentifier cameraColorTarget=renderer.cameraColorTarget;
            #endif
            SetDepthShader(renderingData);
            cmd.BeginSample("Cloud Depth");
            int depthPass = GetEffectiveDownsampling() > 1 ? 0 : 1;
            CustomBlit(cmd,cam.cameraToWorldMatrix,Texture2D.blackTexture,resources.downsampledDepth,depthMat,depthPass); // 深度通过 _CameraDepthTexture 读取。
            cmd.EndSample("Cloud Depth");

            SetRaymarchShader(cam,resources);
            RenderCloudShadow(cmd,cam,resources);

            cmd.BeginSample("Cloud Raymarch");
            CustomBlit(cmd,cam.cameraToWorldMatrix,Texture2D.blackTexture,resources.cloudBuffer,raymarchMat,0);
            cmd.EndSample("Cloud Raymarch");

            RenderTexture cloudTexture=resources.cloudBuffer;
            if(cam.cameraType!=CameraType.Reflection)
            {
                resources.historyIndex=(resources.historyIndex+1)%2;
                cmd.BeginSample("Cloud Reproject");
                if(resources.firstFrame)
                {
                    resources.previousViewProjection=cam.projectionMatrix*cam.worldToCameraMatrix;
                    cmd.Blit(resources.cloudBuffer,resources.historyBuffers[resources.historyIndex]);
                }
                SetReprojectShader(cam,resources);
                CustomBlit(cmd,cam.cameraToWorldMatrix,resources.historyBuffers[resources.historyIndex],resources.historyBuffers[resources.historyIndex^1],reprojectMat,0);
                cmd.EndSample("Cloud Reproject");
                cloudTexture=resources.historyBuffers[resources.historyIndex^1];
            }
            if(cam.cameraType == CameraType.Game || cam.cameraType == CameraType.SceneView)
            {
                ActiveCloudTexture = cloudTexture;
                ActiveCloudCamera = cam;
                activeCloudFrame = Time.frameCount;
            }
            cmd.SetGlobalTexture("_CloudTex_LSPP",cloudTexture);//把完成重投影的云数据交给LSPP与体积雾
            cmd.SetGlobalFloat("_CloudDistanceScale_LSPP",resources.cloudDistanceScale);
            if (IsSuperstormActive())
            {
                Vector2 rawCenterXZ = GetEffectiveSuperstormCenterXZ();
                float stormOuterRadiusWorld = GetEffectiveSuperstormRadius() * GetEffectiveSuperstormMaxRNorm();
                float stormColorBlend = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(GetEffectiveSuperstormBlend() / 0.35f));
                cmd.SetGlobalVector("_CloudStormFogProtect", new Vector4(rawCenterXZ.x, rawCenterXZ.y, stormOuterRadiusWorld, stormColorBlend));
            }
            else
            {
                cmd.SetGlobalVector("_CloudStormFogProtect", Vector4.zero);
            }
            SetBlendShader(cam,resources,cloudTexture);
            CoreUtils.SetKeyword(blendMat,"CLOUD_BLEND_OPAQUE_TEXTURE",useOpaqueTexture);
            cmd.BeginSample("Cloud Blend");
#if UNITY_2022_3_OR_NEWER
            if(useOpaqueTexture)
            {
                CoreUtils.SetRenderTarget(cmd,renderer.cameraColorTargetHandle,renderer.cameraDepthTargetHandle);
                cmd.DrawMesh(RenderingUtils.fullscreenMesh,cam.cameraToWorldMatrix,blendMat,0,0);
            }
            else
#endif
                CustomBlit(cmd,cam.cameraToWorldMatrix,cameraColorTarget,resources.blendBuffer,blendMat,0);
            cmd.EndSample("Cloud Blend");

            if(!useOpaqueTexture)
            {
                cmd.BeginSample("Cloud Blit Back");
                cmd.Blit(resources.blendBuffer,cameraColorTarget);
                cmd.EndSample("Cloud Blit Back");
            }
            context.ExecuteCommandBuffer(cmd);
            CommandBufferPool.Release(cmd);
            resources.previousViewProjection=cam.projectionMatrix*cam.worldToCameraMatrix;
            resources.firstFrame=false;
            resources.frame = (resources.frame + 1) & 1023; // 2 的幂次循环，保证 2×2 子像素 4 帧相位严格连续不断档
            if(Time.frameCount%120==0) CleanupUnusedCameraResources();
        }


        private void RenderCloudShadow(CommandBuffer cmd,Camera cam,CameraResources resources)
        {
            cmd.SetGlobalFloat("_CloudShadowEnabled",0f);
            cmd.SetGlobalFloat("_CloudShadowDebug",0f);
            Shader selected = settings.cloudShadowShader != null ? settings.cloudShadowShader : Shader.Find("Hidden/CloudShadow");
            if(!settings.cloudShadowEnabled || selected == null || settings.baseNoise == null || settings.detailNoise == null || settings.curlNoise == null || (settings.customWeatherMap == null && weatherMap == null))
            {
                ReleaseRenderTexture(ref resources.cloudShadowBuffer);
                ReleaseRenderTexture(ref resources.cloudShadowWorkBuffer);
                resources.cloudShadowReady = false;
                resources.cloudShadowSliceIndex = 0;
                return;
            }
            if(cloudShadowMat == null || cloudShadowMat.shader != selected)
            {
                CoreUtils.Destroy(cloudShadowMat);
                cloudShadowMat = CoreUtils.CreateEngineMaterial(selected);
            }
            //共享本相机已更新的云参数，不单独推进风动画。
            cloudShadowMat.CopyPropertiesFromMaterial(raymarchMat);
            cloudShadowMat.SetVector("_WeatherMapWindUV",raymarchMat.GetVector("_WeatherMapWindUV"));
            if(settings.variableBottomNoise) cloudShadowMat.EnableKeyword("ENVIRO_VARIABLE_BOTTOM");
            else cloudShadowMat.DisableKeyword("ENVIRO_VARIABLE_BOTTOM");
            if(IsSuperstormActive()) cloudShadowMat.EnableKeyword("SUPERSTORM_ENABLED");
            else cloudShadowMat.DisableKeyword("SUPERSTORM_ENABLED");
            int resolution = Mathf.Clamp(settings.cloudShadowResolution,64,1024);
            float size = Mathf.Max(settings.cloudShadowSize,1f);
            Vector2 center = settings.cloudShadowFollowCamera ? new Vector2(cam.transform.position.x,cam.transform.position.z) : settings.cloudShadowCenter;
            float texelSize = size / resolution;
            if(settings.cloudShadowFollowCamera) center = new Vector2(Mathf.Round(center.x / texelSize),Mathf.Round(center.y / texelSize)) * texelSize;
            Vector4 region = new Vector4(center.x,center.y,size,settings.cloudShadowHeight);
            Vector3 cameraPosition = cam.transform.position - settings.cloudScrollOffset;
            Vector4 sphereCenter = new Vector4(cameraPosition.x,-settings.cloudWorldScale,cameraPosition.z,0f);
            Light sun = settings.cloudShadowSun != null ? settings.cloudShadowSun : (settings.directionalLight != null ? settings.directionalLight : RenderSettings.sun);
            Vector3 direction = sun != null ? -sun.transform.forward : Vector3.zero;
            if(direction.sqrMagnitude < 0.0001f) return;
            direction.Normalize();

            int sliceCount = (Application.isPlaying && cam.cameraType != CameraType.Reflection)
                ? Mathf.Clamp(settings.cloudShadowSlices, 1, 8)
                : 1;
            RenderTextureDescriptor descriptor = new RenderTextureDescriptor(resolution,resolution,RenderTextureFormat.RHalf,0);
            bool displayRecreated = EnsureRenderTexture(ref resources.cloudShadowBuffer,resolution,resolution,RenderTextureFormat.RHalf,FilterMode.Bilinear,descriptor,"CloudExer Cloud Shadow " + cam.GetInstanceID());
            bool workRecreated = false;
            if (sliceCount > 1)
            {
                workRecreated = EnsureRenderTexture(ref resources.cloudShadowWorkBuffer,resolution,resolution,RenderTextureFormat.RHalf,FilterMode.Bilinear,descriptor,"CloudExer Cloud Shadow Work " + cam.GetInstanceID());
            }
            else
            {
                ReleaseRenderTexture(ref resources.cloudShadowWorkBuffer);
            }

            float centerJumpSqr = new Vector2(resources.cloudShadowPublishedRegion.x - center.x, resources.cloudShadowPublishedRegion.y - center.y).sqrMagnitude;
            bool needFullRefresh = sliceCount <= 1
                || !resources.cloudShadowReady
                || displayRecreated
                || workRecreated
                || Mathf.Abs(resources.cloudShadowPublishedRegion.z - size) > 0.01f
                || centerJumpSqr > size * size * 0.0625f
                || Vector3.Dot(resources.cloudShadowPublishedSunDir, direction) < 0.995f;

            cloudShadowMat.SetInt("_CloudShadowSteps",Mathf.Clamp(settings.cloudShadowSteps,16,128));
            cloudShadowMat.SetFloat("_CloudShadowResolution",resolution);

            if (needFullRefresh)
            {
                // 首帧、编辑模式、瞬移或太阳剧烈跳变时单帧全量刷新，避免旧影残留
                cloudShadowMat.SetVector("_CloudShadowRegion",region);
                cloudShadowMat.SetVector("_WorldOffset",settings.cloudScrollOffset);
                cloudShadowMat.SetVector("_CloudSphereCenter",sphereCenter);
                cloudShadowMat.SetVector("_LightDir",direction);
                cmd.BeginSample("Cloud Shadow");
                CustomBlit(cmd,Matrix4x4.identity,Texture2D.blackTexture,resources.cloudShadowBuffer,cloudShadowMat,0);
                cmd.EndSample("Cloud Shadow");
                resources.cloudShadowPublishedRegion = region;
                resources.cloudShadowPublishedSunDir = direction;
                resources.cloudShadowReady = true;
                resources.cloudShadowSliceIndex = 0;
                resources.cloudShadowActiveSliceCount = sliceCount;
            }
            else
            {
                // 双缓冲按行切片更新：每个周期锁定同一套区域与太阳方向，每帧仅画 1/N 行，拼齐后 O(1) 交换引用（零拷贝、无撕裂、无毛刺）
                if (resources.cloudShadowActiveSliceCount != sliceCount || resources.cloudShadowSliceIndex >= sliceCount)
                {
                    resources.cloudShadowSliceIndex = 0;
                    resources.cloudShadowActiveSliceCount = sliceCount;
                }
                if (resources.cloudShadowSliceIndex == 0)
                {
                    resources.cloudShadowPendingRegion = region;
                    resources.cloudShadowPendingSphereCenter = sphereCenter;
                    resources.cloudShadowPendingSunDir = direction;
                    resources.cloudShadowPendingWorldOffset = settings.cloudScrollOffset;
                }

                int sliceIndex = resources.cloudShadowSliceIndex;
                int yStart = (resolution * sliceIndex) / sliceCount;
                int yEnd = (resolution * (sliceIndex + 1)) / sliceCount;
                int yHeight = Mathf.Max(1, yEnd - yStart);

                cloudShadowMat.SetVector("_CloudShadowRegion",resources.cloudShadowPendingRegion);
                cloudShadowMat.SetVector("_WorldOffset",resources.cloudShadowPendingWorldOffset);
                cloudShadowMat.SetVector("_CloudSphereCenter",resources.cloudShadowPendingSphereCenter);
                cloudShadowMat.SetVector("_LightDir",resources.cloudShadowPendingSunDir);

                cmd.BeginSample("Cloud Shadow");
                cmd.SetGlobalTexture("_MainTex",Texture2D.blackTexture);
                cmd.SetRenderTarget(resources.cloudShadowWorkBuffer,RenderBufferLoadAction.Load,RenderBufferStoreAction.Store);
                cmd.SetViewport(new Rect(0f,yStart,resolution,yHeight));
                cmd.DrawMesh(RenderingUtils.fullscreenMesh,Matrix4x4.identity,cloudShadowMat,0,0);
                cmd.EndSample("Cloud Shadow");

                resources.cloudShadowSliceIndex = sliceIndex + 1;
                if (resources.cloudShadowSliceIndex >= sliceCount)
                {
                    RenderTexture completed = resources.cloudShadowWorkBuffer;
                    resources.cloudShadowWorkBuffer = resources.cloudShadowBuffer;
                    resources.cloudShadowBuffer = completed;
                    resources.cloudShadowPublishedRegion = resources.cloudShadowPendingRegion;
                    resources.cloudShadowPublishedSunDir = resources.cloudShadowPendingSunDir;
                    resources.cloudShadowSliceIndex = 0;
                }
            }

            cmd.SetGlobalTexture("_CloudShadowTexture",resources.cloudShadowBuffer);
            cmd.SetGlobalVector("_CloudShadowRegion",resources.cloudShadowPublishedRegion);
            cmd.SetGlobalVector("_CloudShadowSunDirection",resources.cloudShadowPublishedSunDir);
            cmd.SetGlobalFloat("_CloudShadowStrength",Mathf.Clamp01(settings.cloudShadowStrength));
            cmd.SetGlobalFloat("_CloudShadowEdgeFade",Mathf.Clamp(settings.cloudShadowEdgeFade,0.01f,0.49f));
            cmd.SetGlobalFloat("_CloudShadowDebug",settings.cloudShadowDebug ? 1f : 0f);
            cmd.SetGlobalFloat("_CloudShadowEnabled",1f);
        }

        private void EnsureMaterials()
        {
            if(raymarchMat==null||raymarchMat.shader!=settings.raymarchShader)
            {
                CoreUtils.Destroy(raymarchMat);
                raymarchMat=CoreUtils.CreateEngineMaterial(settings.raymarchShader);
            }
            if(depthMat==null||depthMat.shader!=settings.depthShader)
            {
                CoreUtils.Destroy(depthMat);
                depthMat=CoreUtils.CreateEngineMaterial(settings.depthShader);
            }
            if(blendMat==null||blendMat.shader!=settings.blendShader)
            {
                CoreUtils.Destroy(blendMat);
                blendMat=CoreUtils.CreateEngineMaterial(settings.blendShader);
            }
            if(reprojectMat==null||reprojectMat.shader!=settings.reprojectShader)
            {
                CoreUtils.Destroy(reprojectMat);
                reprojectMat=CoreUtils.CreateEngineMaterial(settings.reprojectShader);
            }
            if(settings.weatherMapShader!=null&&(weatherMapMat==null||weatherMapMat.shader!=settings.weatherMapShader))
            {
                CoreUtils.Destroy(weatherMapMat);
                weatherMapMat=CoreUtils.CreateEngineMaterial(settings.weatherMapShader);
                weatherMapUsesSampleWind = weatherMapMat.GetTag("WeatherMapWind",false) == "SampleUV";
            }
        }

        private CameraResources GetCameraResources(Camera cam,RenderingData renderingData,bool useOpaqueTexture)
        {
            int cameraID=cam.GetInstanceID();
            if(!cameraResources.TryGetValue(cameraID,out CameraResources resources))
            {
                resources=new CameraResources();
                cameraResources.Add(cameraID,resources);
            }
            RenderTextureDescriptor cameraDescriptor=renderingData.cameraData.cameraTargetDescriptor;
            int effectiveDownsampling = GetEffectiveDownsampling();
            int width=Mathf.Max(1, cam.pixelWidth/effectiveDownsampling);
            int height=Mathf.Max(1, cam.pixelHeight/effectiveDownsampling);
            bool useSubpixel = settings.temporalSubpixel2x2 && cam.cameraType != CameraType.Reflection && width >= 2 && height >= 2;
            int rayWidth = useSubpixel ? ((width + 1) >> 1) : width;
            int rayHeight = useSubpixel ? ((height + 1) >> 1) : height;
            bool useHalfCloudData = !supportsFloatCloudData || (settings.halfPrecisionCloudBuffers && supportsHalfCloudData);
            RenderTextureFormat cloudDataFormat = useHalfCloudData ? RenderTextureFormat.ARGBHalf : RenderTextureFormat.ARGBFloat;
            resources.cloudDistanceScale = useHalfCloudData ? 1000f : 1f;
            bool subpixelChanged = resources.useSubpixel != useSubpixel;
            resources.useSubpixel = useSubpixel;
            resources.historyWidth = width;
            resources.historyHeight = height;
            bool cloudBufferChanged = EnsureRenderTexture(ref resources.cloudBuffer,rayWidth,rayHeight,cloudDataFormat,FilterMode.Bilinear,cameraDescriptor,"CloudExer Cloud Buffer "+cameraID);
            EnsureRenderTexture(ref resources.downsampledDepth,width,height,RenderTextureFormat.RFloat,FilterMode.Point,cameraDescriptor,"CloudExer Depth Buffer "+cameraID);
            if(useOpaqueTexture) ReleaseRenderTexture(ref resources.blendBuffer);
            else EnsureRenderTexture(ref resources.blendBuffer,Mathf.Max(1,cameraDescriptor.width),Mathf.Max(1,cameraDescriptor.height),RenderTextureFormat.ARGBHalf,FilterMode.Bilinear,cameraDescriptor,"CloudExer Blend Buffer "+cameraID);
            if(cam.cameraType!=CameraType.Reflection)
            {
                bool historyChanged = cloudBufferChanged || subpixelChanged;
                historyChanged|=EnsureRenderTexture(ref resources.historyBuffers[0],width,height,cloudDataFormat,FilterMode.Bilinear,cameraDescriptor,"CloudExer History A "+cameraID);
                historyChanged|=EnsureRenderTexture(ref resources.historyBuffers[1],width,height,cloudDataFormat,FilterMode.Bilinear,cameraDescriptor,"CloudExer History B "+cameraID);
                if(historyChanged) resources.firstFrame=true;
            }
            resources.lastFrameUsed=Time.frameCount;
            return resources;
        }

        //--------------------确保渲染纹理可用--------------------
        private bool EnsureRenderTexture(ref RenderTexture texture,int width,int height,RenderTextureFormat format,
            FilterMode filterMode,RenderTextureDescriptor sourceDescriptor,string textureName)
        {
            bool needsRecreate = texture == null || texture.width != width || 
                                 texture.height != height || texture.format != format; // 纹理不存在或尺寸、格式发生变化时需要重建
            if(!needsRecreate) return false; // 原纹理符合要求，直接使用
            ReleaseRenderTexture(ref texture); // 释放旧纹理，避免资源泄漏

            RenderTextureDescriptor descriptor = sourceDescriptor; // 复制原始纹理描述符作为基础配置
            descriptor.width = width;
            descriptor.height = height;
            descriptor.depthBufferBits = 0; // 不需要额外的深度缓冲
            descriptor.msaaSamples = 1; // 关闭多重采样抗锯齿
            descriptor.colorFormat = format; // 设置纹理颜色格式
            descriptor.useMipMap = false; // 不生成 Mipmap，减少显存占用
            descriptor.autoGenerateMips = false; // 关闭 Mipmap 自动生成

            texture = new RenderTexture(descriptor); // 根据描述符创建纹理对象
            texture.name = textureName;
            texture.filterMode = filterMode; // 设置纹理采样过滤方式
            texture.wrapMode = TextureWrapMode.Clamp; // UV 超出 [0,1] 时使用边缘像素，避免重复平铺
            texture.Create(); // 创建底层 GPU 图形资源
            return true; // 本次重新创建了纹理
        }

        private void CleanupUnusedCameraResources()
        {
            if(cameraResources.Count==0) return;
            List<int> removeIDs=null;
            foreach(KeyValuePair<int,CameraResources> pair in cameraResources)
            {
                if(Time.frameCount-pair.Value.lastFrameUsed<=300) continue;
                if(removeIDs==null) removeIDs=new List<int>();
                removeIDs.Add(pair.Key);
            }
            if(removeIDs==null) return;
            for(int index=0;index<removeIDs.Count;index++)
            {
                CameraResources resources=cameraResources[removeIDs[index]];
                ReleaseRenderTexture(ref resources.cloudBuffer);
                ReleaseRenderTexture(ref resources.cloudShadowBuffer);
                ReleaseRenderTexture(ref resources.cloudShadowWorkBuffer);
                ReleaseRenderTexture(ref resources.downsampledDepth);
                ReleaseRenderTexture(ref resources.blendBuffer);
                ReleaseHistoryBuffers(resources);
                cameraResources.Remove(removeIDs[index]);
            }
        }

        private void SetDepthShader(RenderingData renderingData)
        {
            depthMat.EnableKeyword("ENVIROURP");
            int width=renderingData.cameraData.cameraTargetDescriptor.width;
            int height=renderingData.cameraData.cameraTargetDescriptor.height;
            depthMat.SetVector("_CameraDepthTexture_TexelSize",new Vector4(1f/Mathf.Max(1,width),1f/Mathf.Max(1,height),width,height));
        }

        private void SetRaymarchShader(Camera cam,CameraResources resources)
        {
            raymarchMat.EnableKeyword("ENVIROURP");
            if(settings.variableBottomNoise) raymarchMat.EnableKeyword("ENVIRO_VARIABLE_BOTTOM");
            else raymarchMat.DisableKeyword("ENVIRO_VARIABLE_BOTTOM");
            raymarchMat.DisableKeyword("ENVIRO_LIGHTNING");
            raymarchMat.DisableKeyword("ENVIRO_CLOUD_SHADOWS");
            SetDepthBlendingKeyword(raymarchMat);
            raymarchMat.SetTexture("_Noise",settings.baseNoise);
            raymarchMat.SetTexture("_DetailNoise",settings.detailNoise);
            raymarchMat.SetTexture("_CurlNoise",settings.curlNoise);
            if(settings.bottomsOffsetNoise!=null) raymarchMat.SetTexture("_BottomsOffsetNoise",settings.bottomsOffsetNoise);
            if(settings.customWeatherMap!=null) raymarchMat.SetTexture("_WeatherMap",settings.customWeatherMap);
            else if(weatherMap!=null) raymarchMat.SetTexture("_WeatherMap",weatherMap);
            Vector4 weatherMapWindUV = settings.customWeatherMap == null && weatherMapUsesSampleWind
                ? new Vector4(Mathf.Repeat(weatherAnim.x,1f),Mathf.Repeat(weatherAnim.y,1f),0f,0f) : Vector4.zero;
            raymarchMat.SetVector("_WeatherMapWindUV",weatherMapWindUV);
            raymarchMat.SetTexture("_BlueNoise",settings.blueNoise);
            raymarchMat.SetTexture("_DownsampledDepth",resources.downsampledDepth);
            raymarchMat.SetMatrix("_InverseProjection",cam.projectionMatrix.inverse);
            raymarchMat.SetMatrix("_InverseRotation",cam.cameraToWorldMatrix);
            Vector3 worldOffset=settings.cloudScrollOffset;
            raymarchMat.SetVector("_CameraPosition",cam.transform.position-worldOffset);
            raymarchMat.SetVector("_WorldOffset",worldOffset);
            int effectiveSteps = IsSuperstormActive() && superstorm.minPrimarySteps > 0
                ? Mathf.Max(settings.primarySteps, superstorm.minPrimarySteps)
                : settings.primarySteps;
            raymarchMat.SetVector("_Steps",new Vector4(effectiveSteps,effectiveSteps,0f,0f));
            raymarchMat.SetFloat("_CloudDistanceScale",resources.cloudDistanceScale);
            raymarchMat.SetFloat("_CloudDistanceStorageLimit",resources.cloudDistanceScale > 1f ? 65504f * resources.cloudDistanceScale : float.MaxValue);
            
            VolumetricCloudDayNightAdapter dayNight = VolumetricCloudDayNightAdapter.Current;
            float solarTime = dayNight != null ? dayNight.solarTime : settings.solarTime;
            float weatherCoverage = Mathf.Clamp(settings.coverage,-1f,1f);
            float weatherDensity = Mathf.Max(0f,settings.density);
            float stormLightBlend = GetStormLightingBlend();
            float horizonDistance = Mathf.Abs(solarTime - 0.5f);//距离地平线状态有多远
            float horizonMask = 1f - Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(0.05f,0.15f,horizonDistance));//日出黄昏为1，远离地平线为0
            float dayFactor = Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(0.37f,0.53f,solarTime));//深夜为0，白天为1

            // 普通云通道永远保持普通云自身光照参数，绝不被开启超级风暴全局覆写误伤周边普通云
            float normalScatteringIntensity = settings.scatteringIntensity;
            float normalSilverLiningIntensity = settings.silverLiningIntensity;
            float normalEdgeHighlightStrength = settings.edgeHighlightStrength;
            float normalSilverLiningSpread = Mathf.Lerp(2f,settings.silverLiningSpread,dayFactor);//夜间拉满，白天使用Inspector参数
            float normalLightStepModifier = settings.lightStepModifier;
            float normalAbsorption = settings.absorption;
            float normalExtinction = settings.extinction;
            float normalMultiScatterStrength = settings.multiScatterStrength;
            float normalMultiScatterFalloff = settings.multiScatterFalloff;
            float normalAmbientFloor = settings.ambientFloor;
            float normalExposure = settings.exposure;
            
            Light mainLight=settings.directionalLight!=null?settings.directionalLight:RenderSettings.sun;
            Vector3 lightDirection = dayNight != null ? dayNight.lightDirection : (mainLight != null ? -mainLight.transform.forward : Vector3.down);
            raymarchMat.SetVector("_LightDir",lightDirection);

            raymarchMat.SetVector("_CloudsNoiseSettings",new Vector4(settings.baseNoiseUV*settings.baseNoiseUVMultiplier,settings.detailNoiseUV*settings.detailNoiseUVMultiplier,settings.baseNoiseMultiplier,settings.detailNoiseMultiplier));
            raymarchMat.SetVector("_CloudsLighting",new Vector4(normalScatteringIntensity,normalSilverLiningIntensity,normalEdgeHighlightStrength,normalSilverLiningSpread));
            raymarchMat.SetVector("_CloudsLightingExtended",new Vector4(0f,settings.curlIntensity,normalLightStepModifier,normalAbsorption));
            raymarchMat.SetFloat("_Extinction",normalExtinction);
            raymarchMat.SetVector("_CloudsMultiScattering",new Vector4(normalMultiScatterStrength,normalMultiScatterFalloff,normalAmbientFloor,normalExposure));
            raymarchMat.SetVector("_CloudsShape1",new Vector4(settings.bottomShape,settings.midShape,settings.topShape,settings.topLayer));
            raymarchMat.SetVector("_CloudsTowerSettings",new Vector4(Mathf.Max(0f,settings.cumulonimbusTowerStrength),Mathf.Clamp(settings.verticalNoiseStretch,0.35f,1.5f),Mathf.Clamp01(settings.anvilSpread),Mathf.Clamp(settings.powderStrength,0f,1.5f)));

            // 超级风暴独立基础光照走专属通道，在 Shader 中按 stormLocalMask 仅作用于风暴域内，风暴外周边普通云全程不受串扰
            if (superstorm != null)
            {
                float stormSilverLiningIntensity = Mathf.Lerp(superstorm.stormSilverLiningIntensity,5f,horizonMask);
                float stormSilverLiningSpread = Mathf.Lerp(2f,superstorm.stormSilverLiningSpread,dayFactor);
                raymarchMat.SetVector("_SuperstormBaseLightingA",new Vector4(superstorm.stormScatteringIntensity,stormSilverLiningIntensity,superstorm.stormEdgeHighlightStrength,stormSilverLiningSpread));
                raymarchMat.SetVector("_SuperstormBaseLightingB",new Vector4(superstorm.stormAbsorption,superstorm.stormExtinction,superstorm.stormMultiScatterStrength,superstorm.stormMultiScatterFalloff));
                raymarchMat.SetVector("_SuperstormBaseLightingC",new Vector4(superstorm.stormAmbientFloor,superstorm.stormExposure,Mathf.Clamp(superstorm.stormPowderStrength,0f,1.5f),stormLightBlend));
            }
            else
            {
                raymarchMat.SetVector("_SuperstormBaseLightingC",Vector4.zero);
            }
            float bottomCloudHeight=settings.bottomCloudHeight;
            float topCloudHeight=settings.topCloudHeight;
            float thickness=Mathf.Max(0.0001f,topCloudHeight-bottomCloudHeight);
            raymarchMat.SetVector("_CloudsParameter",new Vector4(bottomCloudHeight,topCloudHeight,1f/thickness,settings.cloudWorldScale));
            raymarchMat.SetFloat("_BlueNoiseIntensity",settings.blueNoiseIntensity);
            raymarchMat.SetVector("_CloudDensityScale",new Vector4(weatherDensity,0f,settings.densitySmoothness,0f));
            raymarchMat.SetVector("_CloudsCoverageSettings",new Vector4(weatherCoverage,settings.maxRenderDistance,settings.cloudTypeShaping,settings.rampShape));
            raymarchMat.SetVector("_CloudsAnimation",new Vector4(cloudAnim.x,cloudAnim.y,cloudAnim.z,0f));
            raymarchMat.SetFloat("_WindShearStrength",settings.windShearStrength);
            Vector2 windDirection=settings.windDirection;
            raymarchMat.SetVector("_CloudsWindDirection",new Vector4(windDirection.x*settings.cloudWindDirectionXModifier,windDirection.y*settings.cloudWindDirectionYModifier,weatherAnim.x,weatherAnim.y));
            raymarchMat.SetVector("_CloudsErosionIntensity",new Vector4(1f-settings.baseErosionIntensity,settings.detailErosionIntensity,0f,0f));
            raymarchMat.SetFloat("_LODDistance",settings.lodDistance);
            raymarchMat.SetInt("_Frame",resources.frame);
            // 2×2 分帧模式下每 4 帧推进一次黄金比例相位，保证 2×2 重建网格内相邻像素维持完整蓝噪声空间排斥性
            int noiseFrame = resources.useSubpixel ? (resources.frame >> 2) : resources.frame;
            float temporalPhase = Mathf.Repeat(noiseFrame * 0.61803398875f,1f);
            float temporalPhase2 = Mathf.Repeat(noiseFrame * 0.75487766625f,1f);
            raymarchMat.SetVector("_Randomness",new Vector4(temporalPhase,temporalPhase2,0f,0f));
            raymarchMat.SetVector("_Resolution",new Vector4(resources.cloudBuffer.width,resources.cloudBuffer.height,0f,0f));
            if (resources.useSubpixel)
            {
                Vector2Int jitter = SubpixelOffsets[resources.frame & 3];
                float invHistW = 1f / Mathf.Max(1, resources.historyWidth);
                float invHistH = 1f / Mathf.Max(1, resources.historyHeight);
                raymarchMat.SetVector("_SubpixelUVTransform", new Vector4(
                    2f * resources.cloudBuffer.width * invHistW,
                    2f * resources.cloudBuffer.height * invHistH,
                    (jitter.x - 0.5f) * invHistW,
                    (jitter.y - 0.5f) * invHistH));
                raymarchMat.SetVector("_SubpixelBlueNoise", new Vector4(2f, 2f, jitter.x, jitter.y));
            }
            else
            {
                raymarchMat.SetVector("_SubpixelUVTransform", new Vector4(1f, 1f, 0f, 0f));
                raymarchMat.SetVector("_SubpixelBlueNoise", new Vector4(1f, 1f, 0f, 0f));
            }
            raymarchMat.SetFloat("_DepthTest",settings.depthTest?1f:0f);
            
            raymarchMat.SetFloat("_SolarTime",solarTime);
            ApplySuperstormRaymarchUniforms(raymarchMat, bottomCloudHeight, topCloudHeight, worldOffset);
        }

        private void GetEffectiveSuperstormHeightBounds(float normalBottom, float normalTop, out float stormBottom, out float stormTop)
        {
            if (IsSuperstormActive() && superstorm.overrideBottomCloudHeight)
            {
                stormBottom = Mathf.Max(200f, superstorm.stormBottomCloudHeight);
                float minStormThickness = Mathf.Max(2000f, (normalTop - normalBottom) * 0.5f);
                stormTop = Mathf.Max(normalTop, stormBottom + minStormThickness);
            }
            else
            {
                stormBottom = normalBottom;
                stormTop = normalTop;
            }

            if (ActiveSuperstormPulse.active && Mathf.Abs(ActiveSuperstormPulse.bottomHeightOffset) > 0.1f)
            {
                float origThickness = Mathf.Max(2000f, stormTop - stormBottom);
                stormBottom = Mathf.Max(400f, stormBottom + ActiveSuperstormPulse.bottomHeightOffset);
                stormTop = stormBottom + origThickness;
            }
        }

        private void ApplySuperstormRaymarchUniforms(Material mat, float bottomCloudHeight, float topCloudHeight, Vector3 worldOffset)
        {
            float normalThickness = Mathf.Max(1f, topCloudHeight - bottomCloudHeight);
            if (!IsSuperstormActive())
            {
                mat.DisableKeyword("SUPERSTORM_ENABLED");
                mat.SetVector("_SuperstormHeightParams", new Vector4(bottomCloudHeight, topCloudHeight, 1f / normalThickness, 0f));
                ActiveSuperstormTelemetry = default;
                return;
            }
            mat.EnableKeyword("SUPERSTORM_ENABLED");
            Vector2 rawCenterXZ = GetEffectiveSuperstormCenterXZ();
            Vector2 centerXZ = rawCenterXZ - new Vector2(worldOffset.x, worldOffset.z);
            float radius = GetEffectiveSuperstormRadius();
            float blend = GetEffectiveSuperstormBlend();
            GetEffectiveSuperstormHeightBounds(bottomCloudHeight, topCloudHeight, out float stormBottom, out float stormTop);
            float thickness = Mathf.Max(1f, stormTop - stormBottom);
            mat.SetVector("_SuperstormHeightParams", new Vector4(
                stormBottom,
                stormTop,
                1f / thickness,
                superstorm.overrideBottomCloudHeight ? 1f : 0f));

            bool hasPulse = ActiveSuperstormPulse.active;
            float effectiveEyeRatio = superstorm.eyeRadiusRatio + (hasPulse ? ActiveSuperstormPulse.eyeRadiusBoost : 0f);
            float effectiveGlowIntensity = superstorm.glowIntensity + (hasPulse ? ActiveSuperstormPulse.glowIntensityAdd : 0f);
            float effectiveFunnelDroop = Mathf.Max(0f, superstorm.funnelDroop + (hasPulse ? ActiveSuperstormPulse.funnelDroopAdd : 0f));
            float eyeOpenAmount = hasPulse ? Mathf.Clamp01(ActiveSuperstormPulse.eyeOpenAmount) : 0f;

            float eyeCenterY = stormBottom + thickness * 0.22f - effectiveFunnelDroop * blend * 0.35f;
            ActiveSuperstormTelemetry = new SuperstormTelemetry
            {
                valid = true,
                eyeWorldCenter = new Vector3(rawCenterXZ.x, eyeCenterY, rawCenterXZ.y),
                stormRadius = radius,
                effectiveEyeRadiusRatio = Mathf.Clamp(effectiveEyeRatio, 0.04f, 0.92f),
                eyeOpenAmount = eyeOpenAmount
            };

            mat.SetVector("_SuperstormParams0", new Vector4(centerXZ.x, centerXZ.y, radius, blend));
            mat.SetVector("_SuperstormParams1", new Vector4(
                Mathf.Clamp(effectiveEyeRatio, 0.04f, 0.92f),
                effectiveFunnelDroop,
                Mathf.Max(0f, superstorm.anvilStrength),
                Mathf.Clamp01(superstorm.bottomRaggedness)));
            mat.SetVector("_SuperstormParams2", new Vector4(
                superstormSwirlTime,
                Mathf.Max(0f, superstorm.upwardConvection),
                Mathf.Max(0f, superstorm.ringSkewStrength),
                Mathf.Clamp01(superstorm.spiralArmContrast)));
            mat.SetVector("_SuperstormSpiralShape", new Vector4(Mathf.Clamp01(superstorm.innerSpiralGapWidth),Mathf.Clamp01(superstorm.outerSpiralGapWidth),Mathf.Clamp01(superstorm.spiralIrregularity),Mathf.Clamp01(superstorm.cloudBreakup)));
            mat.SetFloat("_SuperstormOuterCloudAmount",Mathf.Clamp(superstorm.outerCloudAmount, 0f, 2f));
            mat.SetFloat("_SuperstormCoverageBias",Mathf.Clamp(superstorm.coverageOffset, -0.6f, 0.6f));
            float outerSkirtAmount = Mathf.Clamp(superstorm.outerSkirtAmount, 0f, 2f);
            float outerSkirtSpread = GetEffectiveOuterSkirtSpread();
            float stormMaxRNorm = GetEffectiveSuperstormMaxRNorm();
            mat.SetVector("_SuperstormOuterSkirt", new Vector4(outerSkirtAmount, outerSkirtSpread, stormMaxRNorm, eyeOpenAmount));
            mat.SetVector("_SuperstormSeamlessParams", GetSuperstormSeamlessParams());
            mat.SetFloat("_SuperstormSkipNormal", (hasPulse && ActiveSuperstormPulse.skipNormalClouds) ? 1f : 0f);
            mat.SetVector(SuperstormFlowId,superstormFlow);
            mat.SetVector(SuperstormOuterFlowId,superstormOuterFlow);
            mat.SetVector("_SuperstormRingSpeedsA", superstorm.innerRingSpeeds);
            mat.SetVector("_SuperstormRingSpeedsB", new Vector4(
                superstorm.outerRingSpeeds.x,
                superstorm.outerRingSpeeds.y,
                superstorm.smoothRingBlending ? 1f : 0f,
                superstormDeltaSwirlTime));
            mat.SetVector("_SuperstormLighting0", new Vector4(
                Mathf.Max(0f, superstorm.attenuationBoost),
                Mathf.Clamp(superstorm.ambientBoostHeight, 0.05f, 1f),
                Mathf.Max(0f, superstorm.ambientBoostStrength),
                Mathf.Clamp(superstorm.glowFalloffPower, 0.5f, 16f)));
            mat.SetVector("_SuperstormGlowParams", new Vector4(
                Mathf.Clamp(superstorm.glowRadiusRatio, 0.05f, 1.5f),
                Mathf.Clamp(superstorm.glowHeight01, 0.02f, 0.95f),
                Mathf.Max(0f, effectiveGlowIntensity),
                Mathf.Max(0.1f, superstorm.pseudoAttenuationScale)));

            // 云内闪电坐标：落在中气旋内壁附近（Slides 88~91）
            Vector3 boltWorldPos = new Vector3(
                centerXZ.x + lightningOffsetNormalized.x * radius,
                stormBottom + Mathf.Clamp01(lightningOffsetNormalized.y) * thickness,
                centerXZ.y + lightningOffsetNormalized.z * radius);
            float boltIntensity = superstorm.lightningEnabled ? lightningActiveIntensity * superstorm.lightningIntensity : 0f;
            mat.SetVector("_SuperstormLightning0", new Vector4(boltWorldPos.x, boltWorldPos.y, boltWorldPos.z, boltIntensity));
            mat.SetVector("_SuperstormLightning1", new Vector4(Mathf.Max(50f, radius * superstorm.lightningRadiusRatio), 1f, 1f, 1f));

            // 破云洞心虚拟点光源（仅破云期 eyeOpenAmount > 0 生效，常态紫旋涡零开销零改动）
            float breachLightEffIntensity = superstorm.breachLightEnabled
                ? Mathf.Max(0f, superstorm.breachLightIntensity) * eyeOpenAmount
                : 0f;
            mat.SetVector("_SuperstormBreachLight0", new Vector4(
                superstorm.breachLightOffsetXZ.x,
                superstorm.breachLightOffsetXZ.y,
                Mathf.Clamp(superstorm.breachLightHeight01, 0.02f, 0.98f),
                breachLightEffIntensity));
            mat.SetVector("_SuperstormBreachLight1", new Vector4(
                Mathf.Max(500f, radius * Mathf.Clamp(superstorm.breachLightRadiusRatio, 0.25f, 2.5f)),
                Mathf.Max(500f, thickness * 0.92f),
                Mathf.Max(0f, superstorm.breachRimIntensity),
                Mathf.Max(0f, superstorm.breachInnerScatter)));
            mat.SetVector("_SuperstormBreachLight2", new Vector4(
                Mathf.Clamp(superstorm.breachLightShadowDensity, 0.5f, 12f),
                superstorm.breachLightEnabled ? Mathf.Max(0f, superstorm.breachTopRimIntensity) * eyeOpenAmount : 0f,
                0f, 0f));
        }

        private void SetReprojectShader(Camera cam,CameraResources resources)
        {
            SetDepthBlendingKeyword(reprojectMat);
            reprojectMat.SetTexture("_DownsampledDepth",resources.downsampledDepth);
            reprojectMat.SetTexture("_UndersampleCloudTex",resources.cloudBuffer);
            reprojectMat.SetFloat("_CloudDistanceScale",resources.cloudDistanceScale);
            reprojectMat.SetVector("_UndersampleCloudTex_TexelSize",new Vector4(1f/resources.cloudBuffer.width,1f/resources.cloudBuffer.height,resources.cloudBuffer.width,resources.cloudBuffer.height));
            reprojectMat.SetMatrix("_PrevVP",resources.previousViewProjection);
            reprojectMat.SetVector("_ProjectionExtents",currentProjectionExtents);
            reprojectMat.SetMatrix("_CamToWorld",currentCameraTransform);
            reprojectMat.SetFloat("_BlendTime",settings.reprojectionBlendTime);
            reprojectMat.SetFloat("_FirstFrame",resources.firstFrame ? 1f : 0f);
            CoreUtils.SetKeyword(reprojectMat, "CLOUD_SUBPIXEL_2X2", resources.useSubpixel);
            Vector2Int reprojectJitter = resources.useSubpixel ? SubpixelOffsets[resources.frame & 3] : Vector2Int.zero;
            reprojectMat.SetVector("_SubpixelParams", new Vector4(reprojectJitter.x, reprojectJitter.y, resources.historyWidth, resources.historyHeight));
            if (IsSuperstormActive())
            {
                reprojectMat.EnableKeyword("SUPERSTORM_ENABLED");
                Vector3 worldOffset = settings.cloudScrollOffset;
                Vector2 centerXZ = GetEffectiveSuperstormCenterXZ() - new Vector2(worldOffset.x, worldOffset.z);
                reprojectMat.SetVector("_WorldOffset", worldOffset);
                reprojectMat.SetVector("_SuperstormParams0", new Vector4(centerXZ.x, centerXZ.y, GetEffectiveSuperstormRadius(), GetEffectiveSuperstormBlend()));
                reprojectMat.SetVector(SuperstormFlowId,superstormFlow);
                reprojectMat.SetVector(SuperstormOuterFlowId,superstormOuterFlow);
                reprojectMat.SetVector("_SuperstormRingSpeedsA", superstorm.innerRingSpeeds);
                reprojectMat.SetVector("_SuperstormRingSpeedsB", new Vector4(
                    superstorm.outerRingSpeeds.x,
                    superstorm.outerRingSpeeds.y,
                    superstorm.enableMotionVectors ? 1f : 0f,
                    superstormDeltaSwirlTime));
            }
            else
            {
                reprojectMat.DisableKeyword("SUPERSTORM_ENABLED");
            }
        }

        private void SetBlendShader(Camera cam,CameraResources resources,RenderTexture cloudTexture)
        {
            blendMat.EnableKeyword("ENVIROURP");
            SetDepthBlendingKeyword(blendMat);
            blendMat.SetTexture("_CloudTex",cloudTexture);
            blendMat.SetFloat("_CloudDistanceScale",resources.cloudDistanceScale);
            blendMat.SetTexture("_DownsampledDepth",resources.downsampledDepth);
            blendMat.SetVector("_CameraPosition",cam.transform.position-settings.cloudScrollOffset);
            blendMat.SetVector("_ProjectionExtents",currentProjectionExtents);
            blendMat.SetMatrix("_CamToWorld",currentCameraTransform);
            float bottomCloudHeight=settings.bottomCloudHeight;
            float topCloudHeight=settings.topCloudHeight;
            float thickness=Mathf.Max(0.0001f,topCloudHeight-bottomCloudHeight);
            
            Material skyMaterial=RenderSettings.skybox;
            if(skyMaterial!=null&&skyMaterial.HasProperty("_SunTex")&&skyMaterial.HasProperty("_SunDir"))
            {
                blendMat.SetTexture("_SunTex",skyMaterial.GetTexture("_SunTex"));
                blendMat.SetVector("_SunDir",skyMaterial.GetVector("_SunDir"));
                blendMat.SetColor("_SunDiscColor",skyMaterial.GetColor("_SunDiscColor"));
                blendMat.SetFloat("_SunScale",skyMaterial.GetFloat("_SunScale"));
                blendMat.SetFloat("_SunIntensity",skyMaterial.GetFloat("_SunIntensity"));
            }
            else
            {
                blendMat.SetTexture("_SunTex",Texture2D.blackTexture);
                blendMat.SetFloat("_SunIntensity",0f);
            }
            VolumetricCloudDayNightAdapter dayNight = VolumetricCloudDayNightAdapter.Current;
            Color directLightColor = dayNight != null ? settings.directLightColor * dayNight.directLightColor : settings.directLightColor;
            float normalAmbientIntensity=settings.ambientLightIntensity;
            Color ambientColor = settings.ambientColor * normalAmbientIntensity;
            if(dayNight != null) ambientColor *= dayNight.ambientColor;
            float stormAmbientScale = superstorm != null
                ? Mathf.Lerp(1f, superstorm.stormAmbientLightIntensity / Mathf.Max(normalAmbientIntensity, 0.0001f), GetStormLightingBlend())
                : 1f;
            float solarTime = dayNight != null ? dayNight.solarTime : settings.solarTime;
            Shader.SetGlobalColor("_DirectLightColor",directLightColor);
            Shader.SetGlobalColor("_AmbientColor",ambientColor);
            Shader.SetGlobalColor("_WeatherCloudTint",settings.cloudTint);
            Shader.SetGlobalFloat("_AtmosphereColorSaturateDistance",settings.atmosphereColorSaturateDistance);
            Shader.SetGlobalVector("_CloudsParameter",
                new Vector4(bottomCloudHeight,topCloudHeight,1f/thickness,settings.cloudWorldScale));
            Shader.SetGlobalFloat("_SolarTime",solarTime);
            Light mainLightBlend = settings.directionalLight != null ? settings.directionalLight : RenderSettings.sun;
            Vector3 mainSunDir = mainLightBlend != null ? -mainLightBlend.transform.forward : Vector3.up;
            blendMat.SetVector("_MainSunDir", new Vector4(mainSunDir.x, mainSunDir.y, mainSunDir.z, 0f));
            Color coreLinear = settings.darkPurpleCoreColor.linear;
            Color mistLinear = settings.darkPurpleMistColor.linear;
            // 周边普通云浓郁染色仅在超级风暴存在期间生效，随风暴成型度平滑淡入淡出，无风暴时完整还原正常普通云
            float stormActiveNormalWeight = IsSuperstormActive()
                ? Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(GetEffectiveSuperstormBlend() / 0.35f))
                : 0f;
            blendMat.SetVector("_NormalCloudPurpleCore", new Vector4(
                coreLinear.r,
                coreLinear.g,
                coreLinear.b,
                Mathf.Clamp01(settings.darkPurpleCloudStrength) * stormActiveNormalWeight));
            blendMat.SetVector("_NormalCloudPurpleMist", new Vector4(
                mistLinear.r,
                mistLinear.g,
                mistLinear.b,
                Mathf.Clamp(settings.darkPurpleMistIntensity, 0f, 1.5f)));
            float stormOuterExtent = IsSuperstormActive()
                ? GetEffectiveSuperstormMaxRNorm()
                : 1.25f;
            blendMat.SetVector("_NormalCloudPurpleParams", new Vector4(
                Mathf.Clamp(settings.darkPurpleReliefBoost, 0f, 3f),
                Mathf.Clamp(settings.darkPurpleMistWidth, 0.05f, 1f),
                stormOuterExtent,
                stormAmbientScale));
            blendMat.SetVector("_NormalCloudDepthA", new Vector4(
                Mathf.Clamp(settings.darkPurpleNearSaturation, 0.5f, 2.5f),
                Mathf.Clamp(settings.darkPurpleFarSaturation, 0f, 1.5f),
                Mathf.Clamp(settings.darkPurpleNearDarkness, 0.2f, 2f),
                Mathf.Clamp01(settings.darkPurpleFarSoftness)));
            blendMat.SetVector("_NormalCloudDepthB", new Vector4(
                Mathf.Clamp(settings.darkPurpleNearStartRatio, 0.4f, 1.8f),
                Mathf.Max(settings.darkPurpleDepthFarDistance, 10000f),
                0f, 0f));
            if (ActiveSkyMeteor.active && ActiveSkyMeteor.worldRadius > 0.001f)
            {
                blendMat.SetVector("_SkyMeteorBounds", new Vector4(
                    ActiveSkyMeteor.worldCenter.x,
                    ActiveSkyMeteor.worldCenter.y,
                    ActiveSkyMeteor.worldCenter.z,
                    ActiveSkyMeteor.worldRadius));
                blendMat.SetVector("_SkyMeteorParams", new Vector4(
                    Mathf.Clamp01(ActiveSkyMeteor.cloudOcclusionStrength),
                    Mathf.Clamp(ActiveSkyMeteor.glowWrapStrength, 0f, 2f),
                    Mathf.Clamp01(ActiveSkyMeteor.aerialHazeStrength),
                    ActiveSkyMeteor.frontOnlyMode ? 1f : 0f));
                if (ActiveSkyMeteor.frontOnlyMode)
                {
                    Vector2 fwdXZ = ActiveSkyMeteor.frontPlaneDirXZ.sqrMagnitude > 1e-4f
                        ? ActiveSkyMeteor.frontPlaneDirXZ.normalized
                        : Vector2.up;
                    float effStormR = Mathf.Max(GetEffectiveSuperstormRadius(), 500f);
                    float cutoffMeters = ActiveSkyMeteor.frontCutoffRatio * effStormR;
                    float featherMeters = Mathf.Max(Mathf.Clamp(ActiveSkyMeteor.frontFeatherRatio, 0.04f, 0.8f) * effStormR, 400f);
                    blendMat.SetVector("_SkyMeteorFrontPlane", new Vector4(fwdXZ.x, fwdXZ.y, cutoffMeters, featherMeters));
                }
                else
                {
                    blendMat.SetVector("_SkyMeteorFrontPlane", Vector4.zero);
                }
            }
            else
            {
                blendMat.SetVector("_SkyMeteorBounds", Vector4.zero);
                blendMat.SetVector("_SkyMeteorParams", Vector4.zero);
                blendMat.SetVector("_SkyMeteorFrontPlane", Vector4.zero);
            }
            if (IsSuperstormActive())
            {
                blendMat.EnableKeyword("SUPERSTORM_ENABLED");
                GetEffectiveSuperstormHeightBounds(bottomCloudHeight, topCloudHeight, out float stormBottomBlend, out float stormTopBlend);
                float stormThicknessBlend = Mathf.Max(1f, stormTopBlend - stormBottomBlend);
                blendMat.SetVector("_SuperstormHeightParams", new Vector4(
                    stormBottomBlend,
                    stormTopBlend,
                    1f / stormThicknessBlend,
                    superstorm.overrideBottomCloudHeight ? 1f : 0f));
                Vector3 worldOffset = settings.cloudScrollOffset;
                Vector2 centerXZ = GetEffectiveSuperstormCenterXZ() - new Vector2(worldOffset.x, worldOffset.z);
                blendMat.SetVector("_SuperstormParams0", new Vector4(centerXZ.x, centerXZ.y, GetEffectiveSuperstormRadius(), GetEffectiveSuperstormBlend()));
                blendMat.SetVector("_SuperstormLighting0", new Vector4(
                    Mathf.Max(0f, superstorm.attenuationBoost),
                    Mathf.Clamp(superstorm.ambientBoostHeight, 0.05f, 1f),
                    Mathf.Max(0f, superstorm.ambientBoostStrength),
                    Mathf.Clamp(superstorm.glowFalloffPower, 0.5f, 16f)));
                Color effectiveGlowColor = superstorm.glowColor;
                Color effectiveGlowCoreColor = superstorm.glowCoreColor;
                if (ActiveSuperstormPulse.active && ActiveSuperstormPulse.glowColorBlend > 0.001f)
                {
                    float cb = Mathf.Clamp01(ActiveSuperstormPulse.glowColorBlend);
                    Color targetWallColor = superstorm.useBreachLightPalette ? superstorm.breachWallColor : ActiveSuperstormPulse.breachGlowColor;
                    Color targetRimColor = superstorm.useBreachLightPalette ? superstorm.breachRimColor : ActiveSuperstormPulse.breachCoreColor;
                    effectiveGlowColor = Color.Lerp(effectiveGlowColor, targetWallColor, cb);
                    effectiveGlowCoreColor = Color.Lerp(effectiveGlowCoreColor, targetRimColor, cb);
                }
                Color outerPurpleLinear = superstorm.outerPurpleTint.linear;
                Color breachOuterLinear = superstorm.breachDeepOuterColor.linear;
                blendMat.SetColor("_SuperstormGlowColor", effectiveGlowColor);
                blendMat.SetColor("_SuperstormGlowCoreColor", effectiveGlowCoreColor);
                blendMat.SetColor("_SuperstormAmbientTint", superstorm.undersideAmbientTint);
                blendMat.SetVector("_SuperstormOuterTint", new Vector4(
                    outerPurpleLinear.r,
                    outerPurpleLinear.g,
                    outerPurpleLinear.b,
                    Mathf.Clamp01(superstorm.radialColorGradient)));
                blendMat.SetVector("_SuperstormBreachOuterColor", superstorm.useBreachLightPalette
                    ? new Vector4(breachOuterLinear.r, breachOuterLinear.g, breachOuterLinear.b, Mathf.Clamp01(superstorm.breachBodyWarmBlend))
                    : Vector4.zero);
                Color topRimColor = superstorm.useBreachLightPalette ? superstorm.breachTopRimColor : effectiveGlowCoreColor;
                float topRimWeight = superstorm.breachLightEnabled ? Mathf.Clamp(superstorm.breachTopRimIntensity / 3.0f, 0f, 3.5f) : 0f;
                blendMat.SetVector("_SuperstormBreachTopRimColor", new Vector4(topRimColor.r, topRimColor.g, topRimColor.b, topRimWeight));
                float breachGlowBlend = ActiveSuperstormPulse.active
                    ? Mathf.Clamp01(Mathf.Max(ActiveSuperstormPulse.eyeOpenAmount, ActiveSuperstormPulse.glowColorBlend))
                    : 0f;
                float breachEyeOpen = ActiveSuperstormPulse.active
                    ? Mathf.Clamp01(ActiveSuperstormPulse.eyeOpenAmount)
                    : 0f;
                blendMat.SetVector("_SuperstormDarkStyle", new Vector4(
                    Mathf.Clamp01(superstorm.stormBodyDarkness),
                    Mathf.Clamp(superstorm.stormRidgeContrast, 0.5f, 3f),
                    breachGlowBlend,
                    breachEyeOpen));
                blendMat.SetVector("_SuperstormSeamlessParams", GetSuperstormSeamlessParams());
            }
            else
            {
                blendMat.DisableKeyword("SUPERSTORM_ENABLED");
                blendMat.SetVector("_SuperstormHeightParams", Vector4.zero);
                blendMat.SetVector("_SuperstormSeamlessParams", Vector4.zero);
            }
        }

        private void SetDepthBlendingKeyword(Material material)
        {
            if(settings.depthBlending) material.EnableKeyword("ENVIRO_DEPTH_BLENDING");
            else material.DisableKeyword("ENVIRO_DEPTH_BLENDING");
        }

        private void UpdateWeatherMap()
        {
            if(settings.customWeatherMap!=null||weatherMapMat==null) return;
            if(weatherMap==null)
            {
                weatherMap=new RenderTexture(512,512,0,supportsHalfCloudData ? RenderTextureFormat.ARGBHalf : RenderTextureFormat.ARGBFloat,RenderTextureReadWrite.Linear);
                weatherMap.name="CloudExer Weather Map";
                weatherMap.wrapMode=TextureWrapMode.Repeat;
                weatherMap.filterMode=FilterMode.Bilinear;
                weatherMap.Create();
                weatherMapReady = false;
            }
            if(!weatherMap.IsCreated()) { weatherMap.Create(); weatherMapReady = false; }
            float weatherCoverage=Mathf.Clamp(settings.coverage,-1f,1f);
            Vector2 weatherLocationOffset=settings.weatherLocationOffset;
            Vector4 parametersA = new Vector4(weatherCoverage,settings.worleyFreq1,settings.worleyFreq2,settings.dilateCoverage);
            Vector4 parametersB = new Vector4(settings.dilateType,settings.cloudTypeModifier,weatherLocationOffset.x,weatherLocationOffset.y);
            Vector3 bakedWind = weatherMapUsesSampleWind ? Vector3.zero : weatherAnim; // 支持采样端平移的天气图只烘焙静态噪声。
            if(weatherMapReady && cachedWeatherMaterial == weatherMapMat && cachedWeatherParametersA.Equals(parametersA) && cachedWeatherParametersB.Equals(parametersB) && cachedWeatherWind.Equals(bakedWind)) return;
            weatherMapMat.SetFloat("_CoverageLayer1",weatherCoverage);
            weatherMapMat.SetFloat("_WorleyFreq1Layer1",settings.worleyFreq1);
            weatherMapMat.SetFloat("_WorleyFreq2Layer1",settings.worleyFreq2);
            weatherMapMat.SetFloat("_DilateCoverageLayer1",settings.dilateCoverage);
            weatherMapMat.SetFloat("_DilateTypeLayer1",settings.dilateType);
            weatherMapMat.SetFloat("_CloudsTypeModifierLayer1",settings.cloudTypeModifier);
            weatherMapMat.SetVector("_LocationOffset",new Vector4(weatherLocationOffset.x,weatherLocationOffset.y,0f,0f));
            weatherMapMat.SetVector("_WindDirectionLayer1",bakedWind);
            weatherMapMat.SetVector("_WindDirectionLayer2",Vector4.zero);
            Graphics.Blit(null,weatherMap,weatherMapMat);
            cachedWeatherParametersA = parametersA; cachedWeatherParametersB = parametersB; cachedWeatherWind = bakedWind;
            cachedWeatherMaterial = weatherMapMat; weatherMapReady = true;
        }

        private void UpdateWind()
        {
            float dt=Application.isPlaying?Time.deltaTime:0f;
            float windSpeed=settings.windSpeed;
            float windSpeedModifier=settings.windSpeedModifier;
            float cloudWindDirectionXModifier=settings.cloudWindDirectionXModifier;
            float cloudWindDirectionYModifier=settings.cloudWindDirectionYModifier;
            Vector2 windDirection=settings.windDirection;
            cloudAnim+=new Vector3(windSpeed*windSpeedModifier*windDirection.x*cloudWindDirectionXModifier*dt,windSpeed*windSpeedModifier*windDirection.y*cloudWindDirectionYModifier*dt,-settings.windUpwards*dt);
            cloudAnim=WrapCloudAnimation(cloudAnim);
            weatherAnim+=new Vector3(windSpeedModifier*windSpeed*windDirection.x*cloudWindDirectionXModifier*dt*4f,windSpeedModifier*windSpeed*windDirection.y*cloudWindDirectionYModifier*dt*4f,-windSpeed*dt)*settings.cloudTravelSpeed*0.2f;
            UpdateSuperstormAnimation(dt);
        }

        private void UpdateSuperstormAnimation(float dt)
        {
            if (superstorm == null || !superstorm.enabled)
            {
                superstormDeltaSwirlTime = 0f;
                superstormFlow.y = 0f;
                superstormOuterFlow.y = 0f;
                lightningActiveIntensity = 0f;
                return;
            }
            superstormDeltaSwirlTime = dt * superstorm.rotationSpeed;
            superstormSwirlTime += superstormDeltaSwirlTime;
            superstormFlow.y = dt * Mathf.Clamp(superstorm.inwardFlowSpeed,0f,600f);
            superstormFlow.x += superstormFlow.y;
            superstormFlow.z = Mathf.Clamp01(superstorm.bandDifferential);
            float surroundingRotation = Mathf.Clamp01(superstorm.surroundingCloudRotation);
            superstormOuterFlow.y = superstormDeltaSwirlTime * superstorm.outerRingSpeeds.y * surroundingRotation;
            superstormOuterFlow.x = Mathf.Repeat(superstormOuterFlow.x + superstormOuterFlow.y,2f * Mathf.PI);
            superstormOuterFlow.z = Mathf.Clamp(superstorm.surroundingCloudRadius,1.6f,3.2f);
            superstormOuterFlow.w = surroundingRotation > 0f ? 1f : 0f;

            if (!superstorm.lightningEnabled || dt <= 0f)
            {
                lightningActiveIntensity = 0f;
                return;
            }

            lightningCooldown -= dt;
            if (lightningCooldown <= 0f)
            {
                // Slides 88~91：在可调环带内按面积均匀采样（sqrt 补偿），让内壁与外圈旋臂都能自然触发云内放电
                float angle = UnityEngine.Random.Range(0f, Mathf.PI * 2f);
                float minR = Mathf.Clamp(superstorm.lightningSpawnMinRadiusRatio, 0.05f, 1.5f);
                float maxR = Mathf.Max(minR + 0.02f, Mathf.Clamp(superstorm.lightningSpawnMaxRadiusRatio, 0.15f, 1.8f));
                float radial = Mathf.Sqrt(Mathf.Lerp(minR * minR, maxR * maxR, UnityEngine.Random.value));
                float height01 = UnityEngine.Random.Range(0.14f, 0.52f);
                lightningOffsetNormalized = new Vector3(Mathf.Cos(angle) * radial, height01, Mathf.Sin(angle) * radial);
                lightningDuration = UnityEngine.Random.Range(0.16f, 0.34f);
                lightningAge = 0f;
                float freq = Mathf.Max(superstorm.lightningFrequency, 0.05f);
                lightningCooldown = UnityEngine.Random.Range(0.42f, 1.65f) / freq;
            }

            if (lightningAge < lightningDuration)
            {
                lightningAge += dt;
                float t = Mathf.Clamp01(lightningAge / Mathf.Max(lightningDuration, 0.01f));
                // Martin Uman 多回击闪光曲线：双峰急闪 + 快速余辉衰减
                float flicker = Mathf.Pow(Mathf.Abs(Mathf.Sin(t * Mathf.PI * 2.5f)), 1.6f);
                float envelope = Mathf.Pow(1f - t, 1.35f);
                lightningActiveIntensity = flicker * envelope;
            }
            else
            {
                lightningActiveIntensity = 0f;
            }
        }

        private Vector3 WrapCloudAnimation(Vector3 value)
        {
            if(value.x>1f) value.x=-1f;
            else if(value.x<-1f) value.x=1f;
            if(value.y>1f) value.y=-1f;
            else if(value.y<-1f) value.y=1f;
            if(value.z>1f) value.z=-1f;
            else if(value.z<-1f) value.z=1f;
            return value;
        }

        private Vector4 GetProjectionExtents(Camera cam)
        {
            float oneExtentY=cam.orthographic?cam.orthographicSize:Mathf.Tan(0.5f*Mathf.Deg2Rad*cam.fieldOfView);
            float oneExtentX=oneExtentY*cam.aspect;
            return new Vector4(oneExtentX,oneExtentY,0f,0f);
        }

        private void CustomBlit(CommandBuffer cmd,Matrix4x4 matrix,RenderTargetIdentifier source,
            RenderTargetIdentifier target,Material material,int passIndex)
        {
            cmd.SetGlobalTexture("_MainTex",source);
            cmd.SetRenderTarget(target,0,CubemapFace.Unknown,-1);
            cmd.DrawMesh(RenderingUtils.fullscreenMesh,matrix,material,0,passIndex);
        }

        public void Dispose()
        {
            CoreUtils.Destroy(raymarchMat);
            CoreUtils.Destroy(depthMat);
            CoreUtils.Destroy(blendMat);
            CoreUtils.Destroy(reprojectMat);
            CoreUtils.Destroy(weatherMapMat);
            CoreUtils.Destroy(cloudShadowMat);
            Shader.SetGlobalFloat("_CloudShadowEnabled",0f);
            Shader.SetGlobalFloat("_CloudShadowDebug",0f);
            Shader.SetGlobalVector("_CloudStormFogProtect",Vector4.zero);
            foreach(KeyValuePair<int,CameraResources> pair in cameraResources)
            {
                CameraResources resources=pair.Value;
                ReleaseRenderTexture(ref resources.cloudBuffer);
                ReleaseRenderTexture(ref resources.cloudShadowBuffer);
                ReleaseRenderTexture(ref resources.cloudShadowWorkBuffer);
                ReleaseRenderTexture(ref resources.downsampledDepth);
                ReleaseRenderTexture(ref resources.blendBuffer);
                ReleaseHistoryBuffers(resources);
            }
            cameraResources.Clear();
            ReleaseRenderTexture(ref weatherMap);
        }

        private void ReleaseHistoryBuffers(CameraResources resources)
        {
            if(resources.historyBuffers==null) return;
            for(int index=0;index<resources.historyBuffers.Length;index++) ReleaseRenderTexture(ref resources.historyBuffers[index]);
        }

        private void ReleaseRenderTexture(ref RenderTexture texture)
        {
            if(texture==null) return;
            if(texture.IsCreated()) texture.Release();
            if(Application.isPlaying) UnityEngine.Object.Destroy(texture);
            else UnityEngine.Object.DestroyImmediate(texture);
            texture=null;
        }
    }
}
