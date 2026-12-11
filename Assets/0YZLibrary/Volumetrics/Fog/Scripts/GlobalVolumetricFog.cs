using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using System.Collections.Generic;

public enum GlobalFogShape
{
    [InspectorName("盒体")] Box,
    [InspectorName("球体")] Sphere
}

public enum GlobalFogPhaseMode
{
    [InspectorName("普通光照模式")] Compatibility,
    [InspectorName("HG散射")] HenyeyGreenstein
}

public enum GlobalFogNoiseSize
{
    [InspectorName("8")] Size8 = 8,
    [InspectorName("16")] Size16 = 16,
    [InspectorName("32")] Size32 = 32,
    [InspectorName("64")] Size64 = 64,
    [InspectorName("128")] Size128 = 128,
    [InspectorName("256")] Size256 = 256,
    [InspectorName("512")] Size512 = 512
}

public enum GlobalFogLightFallbackMode
{
    [InspectorName("兼容Mode")] Compatibility,
    [InspectorName("工程Mode")] Project
}

public enum GlobalFogFollowMode
{
    [InspectorName("完整XYZ")] FullXYZ,
    [InspectorName("仅XZ平面")] RestrictToXZPlane
}

public enum GlobalFogUpdateMode
{
    [InspectorName("雾体可见时")] WhenFogVolumeIsVisible = 1,
    [InspectorName("相机进入区域时")] WhenCameraIsInsideArea = 2
}

[ExecuteAlways]
[DefaultExecutionOrder(100)]
[RequireComponent(typeof(MeshRenderer), typeof(MeshFilter))]
public class GlobalVolumetricFog : MonoBehaviour
{
    private static readonly List<GlobalVolumetricFog> activeFogVolumes = new List<GlobalVolumetricFog>();
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void RefreshActiveFogVolumes()
    {
        activeFogVolumes.Clear();
        foreach(GlobalVolumetricFog fog in FindObjectsOfType<GlobalVolumetricFog>()) if(fog.isActiveAndEnabled) activeFogVolumes.Add(fog);
    }
    internal static bool HasVisibleFog(Camera camera,int layerMask)
    {
        if(camera == null) return false;
        int cameraMask = camera.cullingMask & layerMask;
        for(int i = 0;i < activeFogVolumes.Count;i++)
        {
            GlobalVolumetricFog fog = activeFogVolumes[i];
            if(fog != null && fog.isActiveAndEnabled && fog.visible && (cameraMask & (1 << fog.gameObject.layer)) != 0 && fog.fogMaterial != null && fog.meshRenderer != null && fog.meshRenderer.enabled && fog.GetCurrentDensity() > 0f) return true;
        }
        return false; // 没有参与当前相机的雾体时，不执行空的深度、模糊与合成
    }

    internal static bool HasSubmittedDistantFog(Camera camera)
    {
        foreach (GlobalVolumetricFog fog in activeFogVolumes)
            if (fog != null && fog.IsDistantFogSubmitted(camera)) return true;
        return false;
    }

    private bool IsDistantFogSubmitted(Camera camera)
    {
        return isActiveAndEnabled && visible && enableDistantFog && distantFogMaterial != null && lastDistantFogSubmissionFrame == Time.frameCount && (camera.cullingMask & (1 << gameObject.layer)) != 0;
    }

    internal static GlobalVolumetricFog GetCacheableDistantFog(Camera camera)
    {
        GlobalVolumetricFog result = null;
        foreach (GlobalVolumetricFog fog in activeFogVolumes)
        {
            if (fog == null || !fog.IsDistantFogSubmitted(camera)) continue;

            if (result != null || fog.distantFogRenderQueue != 2999) return null; // 保留多雾体和其他队列的合成顺序
            result = fog;
        }
        return result;
    }

    internal bool DrawDistantFogToCache(CommandBuffer cmd)
    {
        if (distantFogMaterial == null || meshFilter == null || meshFilter.sharedMesh == null) return false;
        int pass = distantFogMaterial.FindPass("FogVolumeForward");
        if (pass < 0) return false;
        cmd.DrawMesh(meshFilter.sharedMesh,distantFogMatrix,distantFogMaterial,0,pass);
        return true;
    }

    [Header("配置与更新")] [SerializeField, InspectorName("雾配置")]
    private GlobalFogProfile profile;

    [SerializeField, InspectorName("雾管理器")]
    private GlobalFogManager manager;

    [SerializeField, InspectorName("可见")]
    private bool visible = true;

    [SerializeField, InspectorName("启用更新范围")]
    private bool enableUpdateModeOptions;

    [SerializeField, InspectorName("更新模式")]
    private GlobalFogUpdateMode updateMode = GlobalFogUpdateMode.WhenFogVolumeIsVisible;

    [SerializeField, InspectorName("更新模式相机")]
    private Camera updateModeCamera;

    [SerializeField, InspectorName("更新范围")]
    private Bounds updateModeBounds = new Bounds(Vector3.zero, Vector3.one * 100f);

    [SerializeField, Range(0, 5000), InspectorName("渲染队列")]
    private int renderQueue = 3100;

    [SerializeField, InspectorName("排序层ID")]
    private int sortingLayerId;

    [SerializeField, InspectorName("排序顺序")]
    private int sortingOrder;

    [SerializeField, InspectorName("雾体形状")]
    private GlobalFogShape shape = GlobalFogShape.Box;

    [SerializeField, Min(0.01f), InspectorName("最大雾距离")]
    private float maxDistance = 1000f;

    [SerializeField, Range(0f, 1f), InspectorName("最大距离淡出")]
    private float maxDistanceFallOff = 0.1f;

    private static readonly int MaxDistanceDataId =
        Shader.PropertyToID("_MaxDistanceData");

    private static readonly int boundsCenterId = Shader.PropertyToID("_BoundsCenter");
    private static readonly int boundsExtentsId = Shader.PropertyToID("_BoundsExtents");

    private MeshRenderer meshRenderer;
    private Material fogMaterial;
    private Material sourceMaterial;
    private bool ownsFogMaterial;
    private GlobalFogProfile subscribedProfile;
    private GlobalFogManager subscribedManager;
    private bool profileDirty = true;
    private bool materialSettingsDirty = true, distantMaterialSettingsDirty = true;
    private Vector3 lastBoundsCenter, lastBoundsExtents, currentSunDirection;
    private Color currentLightColor, currentAmbientLightColor;
    private Texture2D lastBlueNoiseTexture;
    private bool noiseTurbulenceDirty = true;
    private bool noiseLightingDirty = true;
    private Bounds cameraFrustumBounds;
    private Camera cameraFrustumLastCamera;
    private Vector3 cameraFrustumLastPosition = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
    private Quaternion cameraFrustumLastRotation;
    private readonly Vector3[] cameraFrustumVertices = new Vector3[8];

    [SerializeField, Range(1, 16), InspectorName("光线步进质量")]
    private int raymarchQuality = 6;

    [SerializeField, Min(0.1f), InspectorName("最小步进距离")]
    private float raymarchMinStep = 0.1f;
    
    [SerializeField,Min(0f),InspectorName("步进起点扰动")] private float jittering = 0.5f;
    [SerializeField,Range(0f,2f),InspectorName("主雾颜色抖动")] private float dithering = 1f;
    [SerializeField,InspectorName("使用蓝噪声步进扰动")] private bool useBlueNoiseJitter;
    
    [SerializeField, Min(0f), InspectorName("雾密度")]
    private float density = 0.05f;

    [SerializeField, ColorUsage(true, true), InspectorName("雾颜色")]
    private Color fogColor = new Color(0.75f, 0.82f, 0.9f, 1f);

    private static readonly int RayMarchSettingsId = Shader.PropertyToID("_RayMarchSettings");
    private static readonly int DensityId = Shader.PropertyToID("_Density");
    private static readonly int ColorId = Shader.PropertyToID("_Color");
    private const float FogDensityReferenceDistance = 100f; // Inspector 密度按每 100 米表示
    private const float DistantFogDensityReferenceDistance = 1000f; // 远景距离密度按每 1000 米表示

    [Header("基础噪声")] [SerializeField, InspectorName("基础噪声")]
    private Texture2D noiseTexture;

    [SerializeField, InspectorName("恒定密度")]
    private bool constantDensity;

    [SerializeField, Min(0.01f), InspectorName("噪声尺度")]
    private float noiseScale = 20f;

    [SerializeField, InspectorName("垂直偏移")]
    private float verticalOffset;

    [SerializeField, InspectorName("风向速度")]
    private Vector3 windDirection = new Vector3(0.01f, 0f, 0f);

    private Vector3 windOffset;
    private static readonly int NoiseTexId = Shader.PropertyToID("_NoiseTex");
    private static readonly int NoiseInputTexId = Shader.PropertyToID("_NoiseInputTex");
    private static readonly int NoiseScaleId = Shader.PropertyToID("_NoiseScale");
    private static readonly int WindDirectionId = Shader.PropertyToID("_WindDirection");
    private static readonly int VerticalOffsetId = Shader.PropertyToID("_VerticalOffset");
    
    private static readonly int BlueNoiseId = Shader.PropertyToID("_BlueNoise");
    
    [Header("3D细节噪声")] [SerializeField, InspectorName("启用3D细节噪声")]
    private bool useDetailNoise;

    [SerializeField, InspectorName("3D细节噪声")]
    private Texture3D detailTexture;

    [SerializeField, Min(0.01f), InspectorName("细节尺度")]
    private float detailScale = 0.25f;

    [SerializeField, Range(0f, 1f), InspectorName("细节强度")]
    private float detailStrength = 0.4f;

    [SerializeField, Range(-1f, 1f), InspectorName("细节偏移")]
    private float detailOffset = -0.9f;

    [SerializeField, InspectorName("使用独立细节风向")]
    private bool useCustomDetailNoiseWindDirection = true;

    [SerializeField, InspectorName("细节风向速度")]
    private Vector3 detailNoiseWindDirection = new Vector3(0.004f, -0.0075f, 0f);

    private Vector3 detailWindOffset;
    private static readonly int DetailTexId = Shader.PropertyToID("_DetailTex");
    private static readonly int DetailScaleId = Shader.PropertyToID("_DetailScale");
    private static readonly int DetailStrengthId = Shader.PropertyToID("_DetailStrength");
    private static readonly int DetailOffsetId = Shader.PropertyToID("_DetailOffset");
    private static readonly int DetailWindDirectionId = Shader.PropertyToID("_DetailWindDirection");

    [SerializeField, Range(0f, 3f), InspectorName("噪声强度")]
    private float noiseStrength = 1f;

    [SerializeField, Min(0f), InspectorName("噪声最终倍率")]
    private float noiseFinalMultiplier = 1f;

    [SerializeField, Min(0f), InspectorName("湍流速度")]
    private float turbulence = 0.15f;

    [SerializeField, InspectorName("最终噪声分辨率")]
    private GlobalFogNoiseSize noiseTextureOptimizedSize = GlobalFogNoiseSize.Size256;

    [SerializeField, ColorUsage(false, true), InspectorName("噪声高光颜色")]
    private Color specularColor = new Color(1f, 1f, 0.8f, 1f);

    [SerializeField, Range(0f, 1f), InspectorName("噪声高光阈值")]
    private float specularThreshold = 0.6f;

    [SerializeField, Range(0f, 1f), InspectorName("噪声高光强度")]
    private float specularIntensity = 0.15f;

    private float turbulenceAmount;
    private int lastNoiseAnimationFrame = -1;
    private int lastNoiseLightingFrame;
    private RenderTexture rtTurbulence;
    private RenderTexture rtNoise;
    private static readonly int UseBaseNoiseId = Shader.PropertyToID("_UseBaseNoise");
    private static readonly int TurbulenceAmountId = Shader.PropertyToID("_TurbulenceAmount");
    private static readonly int NoiseStrengthId = Shader.PropertyToID("_NoiseStrength");
    private static readonly int NoiseFinalMultiplierId = Shader.PropertyToID("_NoiseFinalMultiplier");
    private static readonly int NoiseBaseColorId = Shader.PropertyToID("_NoiseBaseColor");
    private static readonly int SpecularColorId = Shader.PropertyToID("_SpecularColor");
    private static readonly int SpecularIntensityId = Shader.PropertyToID("_SpecularIntensity");
    private static readonly int SpecularThresholdId = Shader.PropertyToID("_SpecularThreshold");
    private static readonly int SunDirId = Shader.PropertyToID("_SunDir");
    private Texture2D lastNoiseTexture;
    private float lastTurbulenceAmount = float.NaN;
    private float lastNoiseStrength = float.NaN;
    private float lastNoiseFinalMultiplier = float.NaN;
    private Vector3 lastSunDirection = new Vector3(float.NaN, float.NaN, float.NaN);
    private Color lastTextureBaseColor = new Color(float.NaN, float.NaN, float.NaN, float.NaN);
    private Color lastSpecularColor = new Color(float.NaN, float.NaN, float.NaN, float.NaN);
    private float lastSpecularIntensity = float.NaN;
    private float lastSpecularThreshold = float.NaN;

    [Header("边界与近处清雾")] [SerializeField, Range(0f, 1f), InspectorName("边界淡出比例")]
    private float border = 0.05f;

    [SerializeField, Min(0f), InspectorName("最大近处淡入距离")]
    private float distance;

    [SerializeField, Range(0f, 1f), InspectorName("近处淡入比例")]
    private float distanceFallOff = 0.93f;

    [Header("高度与近远渐变")]
    [SerializeField, InspectorName("启用近远变色")] private bool useDepthGradient;
    [SerializeField, ColorUsage(false), InspectorName("近处雾色倍率")] private Color depthNearColor = Color.white;
    [SerializeField, ColorUsage(false), InspectorName("远处雾色倍率")] private Color depthFarColor = new Color(0.59119487f,0.59119487f,0.59119487f,1f);
    [SerializeField, Min(0f), InspectorName("变色完成的水平距离")] private float depthGradientMaxDistance = 1000f;
    [SerializeField, InspectorName("启用高度密度衰减")] private bool useHeightGradient;
    [SerializeField, Min(0.01f), InspectorName("高度衰减指数")] private float heightFadePower = 0.5f;

    private static readonly int BoundsBorderId = Shader.PropertyToID("_BoundsBorder");
    private static readonly int DistanceDataId = Shader.PropertyToID("_DistanceData");
    private static readonly int DepthNearColorId = Shader.PropertyToID("_DepthNearColor");
    private static readonly int DepthFarColorId = Shader.PropertyToID("_DepthFarColor");
    private static readonly int HeightFadePowerId = Shader.PropertyToID("_HeightFadePower");

    [Header("颜色与光照")] [SerializeField, InspectorName("太阳方向光")]
    private Light sunLight;

    [SerializeField, InspectorName("缺灯回退模式")]
    private GlobalFogLightFallbackMode lightFallbackMode = GlobalFogLightFallbackMode.Compatibility;

    [SerializeField, InspectorName("回退太阳方向")]
    private Vector3 sunDirection = Vector3.up;

    [SerializeField, ColorUsage(false, true), InspectorName("回退太阳颜色")]
    private Color sunColor = new Color(0f, 0.9568f, 0.8392f, 1f);

    [SerializeField, Min(0f), InspectorName("回退太阳强度")]
    private float sunIntensity = 1f;

    [SerializeField, Min(0f), InspectorName("亮度")]
    private float brightness = 1f;

    [SerializeField, Min(0f), InspectorName("环境光倍率")]
    private float ambientLightMultiplier = 1f;

    [SerializeField, Range(0f, 2f), InspectorName("深层遮蔽")]
    private float deepObscurance = 0.5f;

    [SerializeField, Range(0f, 2f), InspectorName("迎光扩散强度")]
    private float lightDiffusionIntensity = 0.4f;

    [SerializeField, Min(0.01f), InspectorName("迎光扩散指数")]
    private float lightDiffusionPower = 32f;
    
    [SerializeField, InspectorName("相位函数模式")]
    private GlobalFogPhaseMode phaseMode = GlobalFogPhaseMode.Compatibility;

    [SerializeField, Range(-0.85f, 0.85f), InspectorName("各向异性 g")]
    private float anisotropy = 0.5f;

    [SerializeField, Range(0f, 1f), InspectorName("整体淡出")]
    private float fadeAlpha = 1f;

    [Header("近似多重散射")]
    [SerializeField, InspectorName("启用近似多重散射")]
    private bool enableMultipleScattering;

    [SerializeField, Range(0f, 1f), InspectorName("近似多重散射强度")]
    private float multipleScatteringIntensity = 0.35f;

    private static readonly int LightColorId = Shader.PropertyToID("_LightColor");
    private static readonly int AmbientLightColorId = Shader.PropertyToID("_AmbientLightColor");
    private static readonly int DetailColorId = Shader.PropertyToID("_DetailColor");
    private static readonly int DeepObscuranceId = Shader.PropertyToID("_DeepObscurance");
    private static readonly int LightDiffusionIntensityId = Shader.PropertyToID("_LightDiffusionIntensity");
    private static readonly int LightDiffusionPowerId = Shader.PropertyToID("_LightDiffusionPower");
    private static readonly int MultipleScatteringIntensityId = Shader.PropertyToID("_MultipleScatteringIntensity");

    [Header("主光阴影")] [SerializeField, InspectorName("接收主光阴影")]
    private bool receiveShadows = true;

    [SerializeField, Range(0f, 1f), InspectorName("阴影强度")]
    private float shadowIntensity = 1f;

    [SerializeField, Range(0f, 1f), InspectorName("阴影密度抵消")]
    private float shadowCancellation;

    [SerializeField, Min(0f), InspectorName("阴影最大距离")]
    private float shadowMaxDistance = 200f;

    [SerializeField, InspectorName("使用主光Cookie")]
    private bool useMainLightCookie = true;

    private static readonly int ShadowIntensityId = Shader.PropertyToID("_ShadowIntensity");
    private static readonly int ShadowCancellationId = Shader.PropertyToID("_ShadowCancellation");
    private static readonly int ShadowMaxDistanceId = Shader.PropertyToID("_ShadowMaxDistance");

    [Header("附加灯光")] [SerializeField, InspectorName("启用附加灯光")]
    private bool enableNativeLights;

    [Header("跟随目标")] [SerializeField, InspectorName("启用跟随")]
    private bool enableFollow = true;

    [SerializeField, InspectorName("跟随目标")]
    private Transform followTarget;

    [SerializeField, InspectorName("跟随模式")]
    private GlobalFogFollowMode followMode = GlobalFogFollowMode.RestrictToXZPlane;

    [SerializeField, InspectorName("跟随偏移")]
    private Vector3 followOffset;

    [Header("远景指数雾")] [SerializeField, InspectorName("启用远景雾")]
    private bool enableDistantFog = true;
    
    [SerializeField,Range(0f,1f),InspectorName("远景雾太阳遮挡强度")]
    private float distantFogSunOcclusionStrength = 0.15f;

    [SerializeField, Min(0f), InspectorName("远景雾起始距离")]
    private float distantFogStartDistance = 1000f;

    [SerializeField, Min(0f), InspectorName("远景距离密度")]
    private float distantFogDistanceDensity = 0.5f;

    [SerializeField, Min(0f), InspectorName("远景雾密度增量")]
    private float distantFogHeightDensity = 0.5f;

    [SerializeField, ColorUsage(false, true), InspectorName("远景雾颜色")]
    private Color distantFogColor = new Color(0.358f, 0.358f, 0.358f, 1f);

    [SerializeField, Range(0f, 1f), InspectorName("远景迎光扩散")]
    private float distantFogDiffusionIntensity = 0.4f;

    [SerializeField, Range(0, 5000), InspectorName("远景雾渲染队列")]
    private int distantFogRenderQueue = 2890;

    [Header("遮挡保护（仅挡远景体积云）")]
    [SerializeField, InspectorName("仅作用于天空与远景云（不遮挡近景物体）")]
    [Tooltip("开启后，雾不会覆盖任何近景不透明物体与实体陨石，只对远景天空与远景体积云生效。")]
    private bool onlyAffectSkyAndDistantClouds = true;

    [SerializeField, Range(0f, 1f), InspectorName("保护近景风暴云不被雾遮挡")]
    [Tooltip("开启后自动避开超级风暴云区域，让雾只遮挡风暴外围的远景普通体积云。")]
    private float protectSuperstormClouds = 1f;

    [SerializeField, Range(0f, 1f), InspectorName("风暴外圈吃雾程度")]
    [Tooltip("0 表示风暴整圈完全免雾；调大后风暴外圈会柔和吃进雾气，消除边界违和感。")]
    private float stormOuterRimFogAmount = 0.55f;

    [SerializeField, Range(0f, 1f), InspectorName("近处普通云最小吃雾")]
    [Tooltip("控制紧贴风暴外围的近景普通云最低吃雾比例，越小近处普通云越清晰浓郁。")]
    private float nearNormalCloudFogMin = 0.14f;

    [SerializeField, Min(10000f), InspectorName("普通云雾渐浓最远距离（米）")]
    [Tooltip("普通云从近景轻雾渐浓到 100% 远景雾的距离（米）。")]
    private float cloudFogFarDistance = 96000f;

    private static readonly int FogProtectionParamsId = Shader.PropertyToID("_FogProtectionParams");
    private static readonly int CloudFogFarDistanceId = Shader.PropertyToID("_CloudFogFarDistance");
    
    private static readonly int PhaseAnisotropyId =
        Shader.PropertyToID("_PhaseAnisotropy");

    private MeshFilter meshFilter;
    private Material distantFogMaterial;
    private Camera distantFogCamera;
    private Matrix4x4 distantFogMatrix;
    private int lastDistantFogSubmissionFrame = -1;
    private static readonly int DistantFogDataId = Shader.PropertyToID("_DistantFogData");
    private static readonly int DistantFogColorId = Shader.PropertyToID("_DistantFogColor");

    [Header("雾洞")]
    [SerializeField,InspectorName("启用雾洞")]
    private bool enableFogVoids = true;
    
    public float Jittering => jittering;
    public float Dithering => dithering;
    public bool UseBlueNoiseJitter => useBlueNoiseJitter;

    private void OnEnable()
    {
        if(!activeFogVolumes.Contains(this)) activeFogVolumes.Add(this);
        meshRenderer = GetComponent<MeshRenderer>();
        meshRenderer.renderingLayerMask = GlobalFogRendererFeature.FogRenderingLayerMask;
        meshFilter = GetComponent<MeshFilter>();
        EnsureRuntimeMaterial();
        RefreshSubscriptions();
        ApplyProfileSettings();
        ValidateSettings();
        if (meshRenderer != null) meshRenderer.enabled = visible && GetCurrentDensity() > 0f;
        distantFogCamera = followTarget != null ? followTarget.GetComponent<Camera>() : null;
        if (distantFogCamera == null)
        {
            distantFogCamera = Camera.main;
        }

        RenderPipelineManager.beginCameraRendering -= OnBeginCameraRenderingFollow;
        RenderPipelineManager.beginCameraRendering += OnBeginCameraRenderingFollow;

        UpdateFollowPosition();
        UpdateBounds();
        DrawDistantFog();
    }

    private void OnBeginCameraRenderingFollow(ScriptableRenderContext context, Camera renderingCam)
    {
        if (!enableFollow || followTarget == null || renderingCam == null) return;
        if (renderingCam.cameraType != CameraType.Game && renderingCam.cameraType != CameraType.SceneView) return;
        if (renderingCam.transform == followTarget || renderingCam == Camera.main)
        {
            UpdateFollowPosition();
            UpdateBounds();
        }
    }

    private void OnValidate()
    {
        ValidateSettings();
        // 仅在切换 Profile 引用或 Profile 资产本身变动时才同步 Profile，避免在组件 Inspector 手动调色/调密度时下一帧被 Profile 强制覆盖弹回
        materialSettingsDirty = true;
        distantMaterialSettingsDirty = true;
        noiseLightingDirty = true;
    }

    private void LateUpdate()
    {
        RefreshSubscriptions();
        if (profileDirty) ApplyProfileSettings();
        if (meshRenderer == null) meshRenderer = GetComponent<MeshRenderer>();
        if (meshRenderer == null) return;
        bool renderNearFog = visible && GetCurrentDensity() > 0f;
        if (meshRenderer.enabled != renderNearFog) meshRenderer.enabled = renderNearFog;
        if (!visible)
        {
            ReleaseDistantFogMaterial();
            return;
        }
        if (enableUpdateModeOptions && !CanUpdate()) return;

        if (Application.isPlaying) //只在运行游戏时更新。
        {
            //更新噪声采样偏移量，让后面的 2D Noise 看起来像被风吹着移动。
            windOffset += windDirection * Time.deltaTime;
            windOffset.x %= 10000f; //位置减去时间产生的偏移 → 得到随时间变化的密度。
            windOffset.y %= 10000f;
            windOffset.z %= 10000f;
            turbulenceAmount += turbulence * Time.deltaTime;
            turbulenceAmount %= 10000f; //限制累计值，避免长时间运行后精度下降
        }

        if (useCustomDetailNoiseWindDirection)
        {
            if (Application.isPlaying)
            {
                detailWindOffset += detailNoiseWindDirection * Time.deltaTime;
                detailWindOffset.x %= 10000f;
                detailWindOffset.y %= 10000f;
                detailWindOffset.z %= 10000f;
            }
        }
        else
        {
            detailWindOffset = windOffset; //关闭独立风向时与基础2D噪声使用相同偏移
        }

        UpdateFollowPosition(); //先移动雾盒
        UpdateBounds(); //再上传移动后的Bounds
        DrawDistantFog();
    }

    public GlobalFogProfile Profile
    {
        get => profile;
        set
        {
            if (profile == value) return;
            profile = value;
            if (isActiveAndEnabled) RefreshSubscriptions();
            profileDirty = true;
        }
    }

    public Material Material => fogMaterial;
    public bool IsVisible => visible;

    public void RefreshSettings()
    {
        profileDirty = true;
        MarkAllDirty();
    }

#if UNITY_EDITOR
    public void RefreshProfilePreview()
    {
        if (!isActiveAndEnabled || profile == null || meshRenderer == null) return;
        RefreshSubscriptions();
        ApplyProfileSettings();
        meshRenderer.enabled = visible && GetCurrentDensity() > 0f;
        if (!visible)
        {
            ReleaseDistantFogMaterial();
            return;
        }
        UpdateBounds(); // Inspector 提交后立刻更新雾材质，暂停时也无需等游戏帧。
        if (!Application.isPlaying || UnityEditor.EditorApplication.isPaused) DrawDistantFog();
    }
#endif

    private void EnsureRuntimeMaterial()
    {
        if (meshRenderer == null) meshRenderer = GetComponent<MeshRenderer>();
        if (meshRenderer == null) return;
        if (ownsFogMaterial && fogMaterial != null && meshRenderer.sharedMaterial == fogMaterial) return;

        Shader fogShader = Shader.Find("GlobalVolumetricFog/GlobalVolumetricFog");
        sourceMaterial = meshRenderer.sharedMaterial;
        if (sourceMaterial != null && sourceMaterial.shader == fogShader)
        {
            fogMaterial = new Material(sourceMaterial);
        }
        else if (fogShader != null)
        {
            fogMaterial = new Material(fogShader);
        }
        else
        {
            fogMaterial = null;
            return;
        }

        fogMaterial.name = gameObject.name + "_GlobalVolumetricFog";
        fogMaterial.hideFlags = HideFlags.HideAndDontSave;
        fogMaterial.DisableKeyword("DISTANT_FOG");
        meshRenderer.sharedMaterial = fogMaterial;
        ownsFogMaterial = true;
        lastNoiseAnimationFrame = -1;
        materialSettingsDirty = true;
    }

    private void RefreshSubscriptions()
    {
        if (subscribedProfile != profile)
        {
            if (subscribedProfile != null) subscribedProfile.SettingsChanged -= HandleProfileChanged;
            subscribedProfile = profile;
            if (subscribedProfile != null) subscribedProfile.SettingsChanged += HandleProfileChanged;
            profileDirty = true;
        }

        GlobalFogManager activeManager = manager != null && manager.isActiveAndEnabled
            ? manager
            : GlobalFogManager.Instance;
        if (subscribedManager == activeManager) return;
        subscribedManager = activeManager;
    }

    private void HandleProfileChanged()
    {
        profileDirty = true;
    }

    private void ApplyProfileSettings()
    {
        profileDirty = false;
        materialSettingsDirty = true;
        distantMaterialSettingsDirty = true;
        if (profile == null) return;
        profile.ValidateSettings();

        renderQueue = profile.renderQueue;
        sortingLayerId = profile.sortingLayerId;
        sortingOrder = profile.sortingOrder;
        shape = profile.shape;
        maxDistance = profile.maxDistance;
        maxDistanceFallOff = profile.maxDistanceFallOff;
        raymarchQuality = profile.raymarchQuality;
        raymarchMinStep = profile.raymarchMinStep;
        jittering = profile.Jittering;
        dithering = profile.Dithering;
        useBlueNoiseJitter = profile.UseBlueNoiseJitter;
        density = profile.density;
        fogColor = profile.fogColor;
        constantDensity = profile.constantDensity;
        noiseTexture = profile.noiseTexture;
        noiseScale = profile.noiseScale;
        verticalOffset = profile.verticalOffset;
        windDirection = profile.windDirection;
        useDetailNoise = profile.useDetailNoise;
        detailTexture = profile.detailTexture;
        detailScale = profile.detailScale;
        detailStrength = profile.detailStrength;
        detailOffset = profile.detailOffset;
        useCustomDetailNoiseWindDirection = profile.useCustomDetailNoiseWindDirection;
        detailNoiseWindDirection = profile.detailNoiseWindDirection;
        noiseStrength = profile.noiseStrength;
        noiseFinalMultiplier = profile.noiseFinalMultiplier;
        turbulence = profile.turbulence;
        noiseTextureOptimizedSize = profile.noiseTextureOptimizedSize;
        specularColor = profile.specularColor;
        specularThreshold = profile.specularThreshold;
        specularIntensity = profile.specularIntensity;
        border = profile.border;
        distance = profile.distance;
        distanceFallOff = profile.distanceFallOff;
        useDepthGradient = profile.useDepthGradient;
        depthNearColor = profile.depthNearColor;
        depthFarColor = profile.depthFarColor;
        depthGradientMaxDistance = profile.depthGradientMaxDistance;
        useHeightGradient = profile.useHeightGradient;
        heightFadePower = profile.heightFadePower;
        lightFallbackMode = profile.lightFallbackMode;
        sunDirection = profile.sunDirection;
        sunColor = profile.sunColor;
        sunIntensity = profile.sunIntensity;
        brightness = profile.brightness;
        ambientLightMultiplier = profile.ambientLightMultiplier;
        deepObscurance = profile.deepObscurance;
        lightDiffusionIntensity = profile.lightDiffusionIntensity;
        lightDiffusionPower = profile.lightDiffusionPower;
        phaseMode = profile.phaseMode;
        anisotropy = profile.anisotropy;
        fadeAlpha = profile.fadeAlpha;
        enableMultipleScattering = profile.enableMultipleScattering;
        multipleScatteringIntensity = profile.multipleScatteringIntensity;
        receiveShadows = profile.receiveShadows;
        shadowIntensity = profile.shadowIntensity;
        shadowCancellation = profile.shadowCancellation;
        shadowMaxDistance = profile.shadowMaxDistance;
        useMainLightCookie = profile.useMainLightCookie;
        enableDistantFog = profile.enableDistantFog;
        distantFogStartDistance = profile.distantFogStartDistance;
        distantFogDistanceDensity = profile.distantFogDistanceDensity;
        distantFogHeightDensity = profile.distantFogHeightDensity;
        distantFogColor = profile.distantFogColor;
        distantFogDiffusionIntensity = profile.distantFogDiffusionIntensity;
        distantFogRenderQueue = profile.distantFogRenderQueue;
        onlyAffectSkyAndDistantClouds = profile.onlyAffectSkyAndDistantClouds;
        protectSuperstormClouds = profile.protectSuperstormClouds;
        stormOuterRimFogAmount = profile.stormOuterRimFogAmount;
        nearNormalCloudFogMin = profile.nearNormalCloudFogMin;
        cloudFogFarDistance = profile.cloudFogFarDistance;
        ValidateSettings();
    }

    private void MarkAllDirty()
    {
        noiseTurbulenceDirty = true;
        noiseLightingDirty = true;
    }

    private void ValidateSettings()
    {
        renderQueue = Mathf.Clamp(renderQueue, 0, 5000);
        distantFogRenderQueue = Mathf.Clamp(distantFogRenderQueue, 0, 5000);
        maxDistance = Mathf.Max(maxDistance, 0.01f);
        maxDistanceFallOff = Mathf.Clamp01(maxDistanceFallOff);
        raymarchQuality = Mathf.Clamp(raymarchQuality,1,16);
        raymarchMinStep = Mathf.Max(raymarchMinStep,0.1f);
        jittering = Mathf.Max(jittering,0f);
        dithering = Mathf.Clamp(dithering,0f,2f);
        density = Mathf.Max(density,0f);
        noiseScale = Mathf.Max(noiseScale, 0.01f);
        noiseStrength = Mathf.Max(noiseStrength, 0f);
        noiseFinalMultiplier = Mathf.Max(noiseFinalMultiplier, 0f);
        detailScale = Mathf.Max(detailScale, 0.01f);
        detailStrength = Mathf.Clamp01(detailStrength);
        border = Mathf.Clamp01(border);
        distance = Mathf.Max(distance, 0f);
        distanceFallOff = Mathf.Clamp01(distanceFallOff);
        depthGradientMaxDistance = Mathf.Max(depthGradientMaxDistance, 0f);
        heightFadePower = Mathf.Max(heightFadePower,0.01f);
        sunIntensity = Mathf.Max(sunIntensity, 0f);
        brightness = Mathf.Max(brightness, 0f);
        ambientLightMultiplier = Mathf.Max(ambientLightMultiplier, 0f);
        deepObscurance = Mathf.Max(deepObscurance, 0f);
        lightDiffusionIntensity = Mathf.Max(lightDiffusionIntensity, 0f);
        lightDiffusionPower = Mathf.Max(lightDiffusionPower, 0.01f);
        anisotropy = Mathf.Clamp(anisotropy, -0.85f, 0.85f);
        fadeAlpha = Mathf.Clamp01(fadeAlpha);
        multipleScatteringIntensity = Mathf.Clamp01(multipleScatteringIntensity);
        shadowIntensity = Mathf.Clamp01(shadowIntensity);
        shadowCancellation = Mathf.Clamp01(shadowCancellation);
        shadowMaxDistance = Mathf.Max(shadowMaxDistance, 0f);
        distantFogStartDistance = Mathf.Max(distantFogStartDistance, 0f);
        protectSuperstormClouds = Mathf.Clamp01(protectSuperstormClouds);
        stormOuterRimFogAmount = Mathf.Clamp01(stormOuterRimFogAmount);
        nearNormalCloudFogMin = Mathf.Clamp01(nearNormalCloudFogMin);
        cloudFogFarDistance = Mathf.Max(cloudFogFarDistance, 10000f);
        distantFogDistanceDensity = Mathf.Max(distantFogDistanceDensity, 0f);
        distantFogHeightDensity = Mathf.Max(distantFogHeightDensity, 0f);
        distantFogDiffusionIntensity = Mathf.Max(distantFogDiffusionIntensity, 0f);
    }

    private bool CanUpdate()
    {
#if UNITY_EDITOR
        if (!Application.isPlaying) return true;
#endif

        Camera camera = updateModeCamera != null ? updateModeCamera : Camera.main;
        if (camera == null) return true;

        Vector3 cameraPosition = camera.transform.position;
        if (updateMode == GlobalFogUpdateMode.WhenCameraIsInsideArea)
        {
            return updateModeBounds.Contains(cameraPosition);
        }

        Quaternion cameraRotation = camera.transform.rotation;
        if (camera != cameraFrustumLastCamera || cameraPosition != cameraFrustumLastPosition ||
            cameraRotation != cameraFrustumLastRotation)
        {
            cameraFrustumLastCamera = camera;
            cameraFrustumLastPosition = cameraPosition;
            cameraFrustumLastRotation = cameraRotation;
            CalculateFrustumBounds(camera);
        }

        return cameraFrustumBounds.Intersects(meshRenderer.bounds);
    }

    private void CalculateFrustumBounds(Camera camera)
    {
        float nearClip = camera.nearClipPlane;
        float farClip = camera.farClipPlane;
        cameraFrustumVertices[0] = camera.ViewportToWorldPoint(new Vector3(0f, 0f, nearClip));
        cameraFrustumVertices[1] = camera.ViewportToWorldPoint(new Vector3(0f, 1f, nearClip));
        cameraFrustumVertices[2] = camera.ViewportToWorldPoint(new Vector3(1f, 0f, nearClip));
        cameraFrustumVertices[3] = camera.ViewportToWorldPoint(new Vector3(1f, 1f, nearClip));
        cameraFrustumVertices[4] = camera.ViewportToWorldPoint(new Vector3(0f, 0f, farClip));
        cameraFrustumVertices[5] = camera.ViewportToWorldPoint(new Vector3(0f, 1f, farClip));
        cameraFrustumVertices[6] = camera.ViewportToWorldPoint(new Vector3(1f, 0f, farClip));
        cameraFrustumVertices[7] = camera.ViewportToWorldPoint(new Vector3(1f, 1f, farClip));
        cameraFrustumBounds = new Bounds(cameraFrustumVertices[0], Vector3.zero);
        for (int index = 1; index < cameraFrustumVertices.Length; index++)
        {
            cameraFrustumBounds.Encapsulate(cameraFrustumVertices[index]);
        }
    }

    private void UpdateFollowPosition()
    {
        if (!enableFollow || followTarget == null)
        {
            return;
        }

        Vector3 position = followTarget.position;
        if (followMode == GlobalFogFollowMode.RestrictToXZPlane)
        {
            position.y = this.transform.position.y;
        }

        position += followOffset;
        if (!transform.position.Equals(position)) transform.position = position;
    }

    private bool RecreateNoiseRenderTexture(ref RenderTexture texture,int width,int height,RenderTextureFormat format,string textureName)
    {
        if (texture != null && texture.width == width && texture.height == height && texture.IsCreated()) return false;
        if (texture != null)
        {
            texture.Release();
            if (Application.isPlaying) Destroy(texture);
            else DestroyImmediate(texture);
        }

        texture = new RenderTexture(width,height,0,format,RenderTextureReadWrite.Linear);
        texture.name = textureName;
        texture.hideFlags = HideFlags.DontSave;
        texture.wrapMode = TextureWrapMode.Repeat;
        texture.filterMode = FilterMode.Bilinear;
        texture.useMipMap = false;
        texture.autoGenerateMips = false;
        texture.Create();
        return true;
    }

    private void ReleaseNoiseRenderTexture(ref RenderTexture texture)
    {
        if (texture == null) return;
        texture.Release();
        if (Application.isPlaying) Destroy(texture);
        else DestroyImmediate(texture);
        texture = null;
    }

    private Color ApplyRuntimeFogTint(Color source)
    {
        Color tint = subscribedManager != null ? subscribedManager.FogTint : Color.white;
        return new Color(source.r * tint.r,source.g * tint.g,source.b * tint.b,source.a);
    }

    private Color GetCurrentFogColor()
    {
        return ApplyRuntimeFogTint(fogColor);
    }

    private float GetCurrentDensity()
    {
        float densityMultiplier = subscribedManager != null ? subscribedManager.DensityMultiplier : 1f;
        return Mathf.Max(0f,density * densityMultiplier / FogDensityReferenceDistance);
    }

    private void UpdateNoiseTextures(int frame,bool applyMaterialSettings,float nearDensity)
    {
        Light activeSunLight = subscribedManager != null ? subscribedManager.Sun : sunLight;
        bool hasSunLight = activeSunLight != null && activeSunLight.type == LightType.Directional;
        bool useProjectFallback = !hasSunLight && lightFallbackMode == GlobalFogLightFallbackMode.Project;
        currentSunDirection = hasSunLight ? -activeSunLight.transform.forward : (sunDirection.sqrMagnitude > 0.0001f ? sunDirection.normalized : Vector3.up);
        Color currentSunColor = hasSunLight ? activeSunLight.color : (useProjectFallback ? sunColor : Color.white);
        float currentSunIntensity =
            hasSunLight ? activeSunLight.intensity : (useProjectFallback ? Mathf.Max(sunIntensity, 0f) : 1f);

        Color currentFogColor = GetCurrentFogColor();
        float brightnessMultiplier = subscribedManager != null ? subscribedManager.BrightnessMultiplier : 1f;
        float multipleScatteringMultiplier = subscribedManager != null ? subscribedManager.MultipleScatteringMultiplier : 1f;
        float dayLight = Mathf.Clamp01(1f + currentSunDirection.y * 2f);
        float moonLight = 0f; // 独立系统阶段固定为0，后续昼夜系统在这里输入
        float colorSpaceMultiplier = QualitySettings.activeColorSpace == ColorSpace.Gamma ? 2f : 1.33f;

        Color ambientMultiplied = subscribedManager != null ?
            subscribedManager.AmbientColor :
            RenderSettings.ambientLight * RenderSettings.ambientIntensity;
        
        currentAmbientLightColor = ambientMultiplied * ambientLightMultiplier;
        
        currentLightColor = currentSunColor * (dayLight * currentSunIntensity * brightness * brightnessMultiplier * colorSpaceMultiplier);
        currentLightColor.a = currentFogColor.a * fadeAlpha;
        if (nearDensity <= 0f) return; // 远景雾仍使用上面的光照，近景噪声无需生成。

        float fogIntensity = 1.15f * (dayLight + moonLight);
        Color ambientFogTint = new Color(
            ambientMultiplied.r * currentFogColor.r,
            ambientMultiplied.g * currentFogColor.g,
            ambientMultiplied.b * currentFogColor.b,
            currentFogColor.a);
        Color textureBaseColor = Color.Lerp(ambientFogTint,currentFogColor * fogIntensity,fogIntensity);
        Color detailColor = new Color(textureBaseColor.r * 0.5f, textureBaseColor.g * 0.5f, textureBaseColor.b * 0.5f,
            0f);

        fogMaterial.SetFloat(DensityId,nearDensity);
        fogMaterial.SetColor(ColorId,currentFogColor);
        fogMaterial.SetVector(SunDirId,currentSunDirection);
        fogMaterial.SetColor(LightColorId,currentLightColor);
        fogMaterial.SetColor(AmbientLightColorId,currentAmbientLightColor);
        fogMaterial.SetColor(DetailColorId,detailColor);

        float currentMultipleScatteringIntensity = Mathf.Clamp01(multipleScatteringIntensity * multipleScatteringMultiplier);
        fogMaterial.SetFloat(MultipleScatteringIntensityId,currentMultipleScatteringIntensity);
        if (enableMultipleScattering && currentMultipleScatteringIntensity > 0f) fogMaterial.EnableKeyword("FOG_MULTIPLE_SCATTERING");
        else fogMaterial.DisableKeyword("FOG_MULTIPLE_SCATTERING");

        bool useBaseNoise = !constantDensity && noiseTexture != null && noiseFinalMultiplier > 0f;
        if (applyMaterialSettings) fogMaterial.SetFloat(UseBaseNoiseId,useBaseNoise ? 1f : 0f);
        if (!useBaseNoise)
        {
            if (applyMaterialSettings) fogMaterial.SetTexture(NoiseTexId,Texture2D.whiteTexture);
            ReleaseNoiseRenderTexture(ref rtTurbulence);
            ReleaseNoiseRenderTexture(ref rtNoise);
            lastNoiseTexture = null;
            return;
        }

        if (lastNoiseTexture != noiseTexture || lastTurbulenceAmount != turbulenceAmount ||
            lastNoiseStrength != noiseStrength ||
            lastNoiseFinalMultiplier != noiseFinalMultiplier)
        {
            noiseTurbulenceDirty = true;
        }

        int finalNoiseSize = Mathf.Min(noiseTexture.width, Mathf.Max(32, (int)noiseTextureOptimizedSize));
        RenderTextureFormat turbulenceFormat = RenderingUtils.SupportsGraphicsFormat(GraphicsFormat.R16_SFloat,FormatUsage.Linear | FormatUsage.Render) ? RenderTextureFormat.RHalf : RenderTextureFormat.ARGBHalf;
        if (RecreateNoiseRenderTexture(ref rtTurbulence,noiseTexture.width,noiseTexture.height,turbulenceFormat,"GlobalFog_Turbulence")) noiseTurbulenceDirty = true;
        bool noiseRecreated = RecreateNoiseRenderTexture(ref rtNoise,finalNoiseSize,finalNoiseSize,RenderTextureFormat.ARGBHalf,"GlobalFog_Noise");

        float specularRange = Mathf.Max(1.0001f - specularThreshold, 0.0001f);
        float sunVerticalFactor = currentSunDirection.y > 0f
            ? 1f - currentSunDirection.y
            : 1f + currentSunDirection.y;

        float adjustedSpecularThreshold = sunVerticalFactor / specularRange;

        if (lastSunDirection != currentSunDirection || lastTextureBaseColor != textureBaseColor ||
            lastSpecularColor != specularColor || lastSpecularIntensity != specularIntensity ||
            lastSpecularThreshold != adjustedSpecularThreshold)
        {
            noiseLightingDirty = true;
        }

        if (noiseRecreated || ((noiseTurbulenceDirty || noiseLightingDirty) && (!Application.isPlaying || frame - lastNoiseLightingFrame >= 3)))
        {
            if (noiseTurbulenceDirty) // 湍流图只有边缘光读取，重画前才烘最新相位
            {
                fogMaterial.SetTexture(NoiseInputTexId,noiseTexture);
                fogMaterial.SetFloat(TurbulenceAmountId,turbulenceAmount);
                fogMaterial.SetFloat(NoiseStrengthId,noiseStrength);
                fogMaterial.SetFloat(NoiseFinalMultiplierId,noiseFinalMultiplier);
                Graphics.Blit(null,rtTurbulence,fogMaterial,1);
                lastTurbulenceAmount = turbulenceAmount;
                noiseTurbulenceDirty = false;
            }
            fogMaterial.SetTexture(NoiseInputTexId, rtTurbulence);
            fogMaterial.SetColor(NoiseBaseColorId, textureBaseColor);
            fogMaterial.SetColor(SpecularColorId, specularColor);
            fogMaterial.SetFloat(SpecularIntensityId, specularIntensity);
            fogMaterial.SetFloat(SpecularThresholdId, adjustedSpecularThreshold);
            Graphics.Blit(null, rtNoise, fogMaterial, 2);
            lastNoiseLightingFrame = frame;
            noiseLightingDirty = false;
            lastSunDirection = currentSunDirection;
            lastTextureBaseColor = textureBaseColor;
            lastSpecularColor = specularColor;
            lastSpecularIntensity = specularIntensity;
            lastSpecularThreshold = adjustedSpecularThreshold;
        }

        if (applyMaterialSettings || noiseRecreated) fogMaterial.SetTexture(NoiseTexId,rtNoise);
        lastNoiseTexture = noiseTexture;
        lastNoiseStrength = noiseStrength;
        lastNoiseFinalMultiplier = noiseFinalMultiplier;
    }

    private void OnDisable()
    {
        RenderPipelineManager.beginCameraRendering -= OnBeginCameraRenderingFollow;
        activeFogVolumes.Remove(this);
        if (subscribedProfile != null) subscribedProfile.SettingsChanged -= HandleProfileChanged;
        subscribedProfile = null;
        subscribedManager = null;
        ReleaseNoiseRenderTexture(ref rtTurbulence);
        ReleaseNoiseRenderTexture(ref rtNoise);

        if(distantFogMaterial != null)
        {
            if(Application.isPlaying) Destroy(distantFogMaterial);
            else DestroyImmediate(distantFogMaterial);
            distantFogMaterial = null;
        }

        if (meshRenderer != null && meshRenderer.sharedMaterial == fogMaterial)
        {
            meshRenderer.sharedMaterial = sourceMaterial;
        }

        if (ownsFogMaterial && fogMaterial != null)
        {
            if (Application.isPlaying) Destroy(fogMaterial);
            else DestroyImmediate(fogMaterial);
        }

        fogMaterial = null;
        sourceMaterial = null;
        ownsFogMaterial = false;
    }

    private void UpdateBounds()
    {
        if (meshRenderer == null) meshRenderer = GetComponent<MeshRenderer>();
        if (fogMaterial == null) EnsureRuntimeMaterial();
        if (fogMaterial == null || meshRenderer == null) return;
        int frame = Time.frameCount;
        float nearDensity = GetCurrentDensity();
        if (nearDensity <= 0f)
        {
            UpdateNoiseTextures(frame,false,nearDensity);
            return;
        }

        Texture2D blueNoiseTexture = subscribedManager != null ? subscribedManager.BlueNoiseTexture : null;
        bool applyMaterialSettings = materialSettingsDirty || lastBlueNoiseTexture != blueNoiseTexture;
        if (applyMaterialSettings) ApplyMaterialSettings(blueNoiseTexture);

        if (!transform.rotation.Equals(Quaternion.identity)) transform.rotation = Quaternion.identity;
        Vector3 center = transform.position;
        Vector3 scale = transform.localScale;
        if (shape == GlobalFogShape.Sphere && scale.z != scale.x)
        {
            scale.z = scale.x;
            transform.localScale = scale;
        }
        Vector3 extents = transform.lossyScale * 0.5f;
        if (shape == GlobalFogShape.Sphere) extents.x *= extents.x; // Sphere 模式上传半径平方

        if (applyMaterialSettings || !lastBoundsCenter.Equals(center))
        {
            fogMaterial.SetVector(boundsCenterId,center);
            lastBoundsCenter = center;
        }
        if (applyMaterialSettings || !lastBoundsExtents.Equals(extents))
        {
            float safeBorder = Mathf.Clamp01(border);
            Vector4 boundsBorder = new Vector4(extents.x * safeBorder + 0.0001f,extents.x * (1f - safeBorder),extents.z * safeBorder + 0.0001f,extents.z * (1f - safeBorder));
            fogMaterial.SetVector(BoundsBorderId,boundsBorder);
            fogMaterial.SetVector(boundsExtentsId,extents);
            lastBoundsExtents = extents;
        }

        UpdateNoiseTextures(frame,applyMaterialSettings,nearDensity);
        if (!Application.isPlaying || lastNoiseAnimationFrame < 0 || frame - lastNoiseAnimationFrame >= 2)
        {
            fogMaterial.SetVector(WindDirectionId,windOffset);
            fogMaterial.SetVector(DetailWindDirectionId,detailWindOffset);
            lastNoiseAnimationFrame = frame;
        }
        UpdateFogVoids();
    }

    private void ApplyMaterialSettings(Texture2D blueNoiseTexture)
    {
        materialSettingsDirty = false;
        lastBlueNoiseTexture = blueNoiseTexture;
        meshRenderer.sortingLayerID = sortingLayerId;
        meshRenderer.sortingOrder = sortingOrder;
        fogMaterial.renderQueue = renderQueue;
        CoreUtils.SetKeyword(fogMaterial,"SHAPE_SPHERE",shape == GlobalFogShape.Sphere);
        CoreUtils.SetKeyword(fogMaterial,"SHAPE_BOX",shape != GlobalFogShape.Sphere);
        CoreUtils.SetKeyword(fogMaterial,"FOG_BORDER",border > 0f);

        float safeMaxDistance = Mathf.Max(0.01f, maxDistance);

        float maxDistanceFadeLength =
            safeMaxDistance * maxDistanceFallOff + 1.0f;

        fogMaterial.SetVector
            (MaxDistanceDataId, new Vector4(safeMaxDistance, maxDistanceFadeLength, maxDistanceFallOff, 0.0f));

        float safeDistance = Mathf.Max(distance, 0f);
        float distanceFadeEnd = safeDistance * distanceFallOff;
        float distanceFadeScale = distanceFadeEnd > 0f ? Mathf.Min(1f / distanceFadeEnd, float.MaxValue) : 0f;
        float depthGradientScale = 1f / Mathf.Max(depthGradientMaxDistance,0.0001f);
        fogMaterial.SetVector
            (DistanceDataId, new Vector4(0f, 0f, depthGradientScale, distanceFadeScale));

        if (distanceFadeEnd > 0f) fogMaterial.EnableKeyword("FOG_DISTANCE");
        else fogMaterial.DisableKeyword("FOG_DISTANCE");

        if (useDepthGradient)
        {
            fogMaterial.SetVector(DepthNearColorId,depthNearColor);
            fogMaterial.SetVector(DepthFarColorId,depthFarColor);
            fogMaterial.EnableKeyword("DEPTH_GRADIENT");
        }
        else fogMaterial.DisableKeyword("DEPTH_GRADIENT");

        if (useHeightGradient)
        {
            fogMaterial.SetFloat(HeightFadePowerId,heightFadePower);
            fogMaterial.EnableKeyword("HEIGHT_GRADIENT");
        }
        else fogMaterial.DisableKeyword("HEIGHT_GRADIENT");

        int safeQuality = Mathf.Clamp(raymarchQuality,1,16);
        float safeMinStep = Mathf.Max(raymarchMinStep,0.1f);
        float profileDithering = dithering * 0.01f;
        fogMaterial.SetVector(RayMarchSettingsId,new Vector4(1.0f / safeQuality,profileDithering,jittering,safeMinStep));

        fogMaterial.SetTexture(BlueNoiseId,blueNoiseTexture);
        CoreUtils.SetKeyword(fogMaterial,"FOG_BLUE_NOISE",useBlueNoiseJitter && blueNoiseTexture != null);
        fogMaterial.SetFloat(DeepObscuranceId,deepObscurance);
        fogMaterial.SetFloat(LightDiffusionIntensityId,lightDiffusionIntensity);
        fogMaterial.SetFloat(LightDiffusionPowerId,lightDiffusionPower);
        fogMaterial.SetFloat(PhaseAnisotropyId,anisotropy);
        CoreUtils.SetKeyword(fogMaterial,"FOG_HG_PHASE",phaseMode == GlobalFogPhaseMode.HenyeyGreenstein);

        float noiseSamplingScale = 0.1f / Mathf.Max(noiseScale, 0.0001f);
        float detailSamplingScale = noiseSamplingScale / Mathf.Max(detailScale, 0.0001f);
        fogMaterial.SetFloat(NoiseScaleId, noiseSamplingScale);
        fogMaterial.SetFloat(DetailScaleId, detailSamplingScale);
        fogMaterial.SetFloat(VerticalOffsetId, verticalOffset);
        fogMaterial.SetTexture(DetailTexId, detailTexture);
        fogMaterial.SetFloat(DetailStrengthId, detailStrength);
        fogMaterial.SetFloat(DetailOffsetId, detailOffset);

        if (useDetailNoise && detailTexture != null) fogMaterial.EnableKeyword("DETAIL_NOISE");
        else fogMaterial.DisableKeyword("DETAIL_NOISE");

        fogMaterial.SetFloat(ShadowIntensityId, Mathf.Clamp01(shadowIntensity));
        fogMaterial.SetFloat(ShadowCancellationId, Mathf.Clamp01(shadowCancellation));
        fogMaterial.SetFloat(ShadowMaxDistanceId, Mathf.Max(shadowMaxDistance, 0f));

        bool useRealtimeShadows =
            receiveShadows && shadowMaxDistance > 0f && (shadowIntensity > 0f || shadowCancellation > 0f);
        if (useRealtimeShadows) fogMaterial.EnableKeyword("FOG_SHADOWS");
        else fogMaterial.DisableKeyword("FOG_SHADOWS");

        if (useMainLightCookie) fogMaterial.EnableKeyword("FOG_COOKIE");
        else fogMaterial.DisableKeyword("FOG_COOKIE");

        if (enableNativeLights) fogMaterial.EnableKeyword("NATIVE_LIGHTS");
        else fogMaterial.DisableKeyword("NATIVE_LIGHTS");

        fogMaterial.SetVector(FogProtectionParamsId, new Vector4(
            onlyAffectSkyAndDistantClouds ? 1f : 0f,
            Mathf.Clamp01(protectSuperstormClouds),
            Mathf.Clamp01(stormOuterRimFogAmount),
            Mathf.Clamp01(nearNormalCloudFogMin)));
        fogMaterial.SetFloat(CloudFogFarDistanceId, Mathf.Max(cloudFogFarDistance, 10000f));
    }

    private void UpdateFogVoids()
    {
        if(!enableFogVoids)
        {
            fogMaterial.DisableKeyword("FOG_VOIDS");
            return;
        }

        GlobalFogVoidManager voidManager = GlobalFogVoidManager.Instance;

        if(voidManager != null && voidManager.ApplyToMaterial(fogMaterial))
        {
            fogMaterial.EnableKeyword("FOG_VOIDS");
        }
        else
        {
            fogMaterial.DisableKeyword("FOG_VOIDS");
        }
    }
    
    // 使用和 Shader 相同的固定密度权重估算远景雾的太阳透射率。
    public float GetDistantFogSunVisibility(Camera camera, Vector3 sunDirection)
    {
        //如果雾没显示 ,远景雾没开,相机为空,太阳无效
        if(!isActiveAndEnabled || !visible || !enableDistantFog || camera == null) return 1f;
        if(sunDirection.sqrMagnitude < 0.000001f) return 1f;
        float rayLength = camera.farClipPlane;
        float startDistance = Mathf.Min(distantFogStartDistance, rayLength);
        float densityMultiplier = subscribedManager != null ? subscribedManager.DensityMultiplier : 1f;
        float distanceDensity = Mathf.Max(distantFogDistanceDensity * densityMultiplier / DistantFogDensityReferenceDistance,0f);
        float densityBoost = Mathf.Max(distantFogHeightDensity * densityMultiplier,0f);
        float distanceTerm = Mathf.Max((rayLength - startDistance) * distanceDensity,0f);
        float fogTerm = distanceTerm * (1f + densityBoost) * distantFogSunOcclusionStrength;
        float fogOpacity = (1f - Mathf.Pow(2f,-fogTerm)) * distantFogColor.a;//雾的不透明度
        return 1f - Mathf.Clamp01(fogOpacity);
    }




    private void DrawDistantFog()
    {
        if (!visible || !enableDistantFog || meshFilter == null || meshFilter.sharedMesh == null || fogMaterial == null)
        {
            ReleaseDistantFogMaterial();
            return;
        }

        if (distantFogMaterial == null) 
        {
            distantFogMaterial = new Material(fogMaterial.shader);
            distantFogMaterial.name = "GlobalVolumetricFog_Distant";
            distantFogMaterial.hideFlags = HideFlags.HideAndDontSave;
            distantFogMaterial.EnableKeyword("DISTANT_FOG");
            distantMaterialSettingsDirty = true;
        }
        
        if(distantFogCamera == null) distantFogCamera = Camera.main;
        float startDistance = Mathf.Max(distantFogStartDistance, 0f);
        if (distantFogCamera != null)
        {
            startDistance = Mathf.Min(startDistance, distantFogCamera.farClipPlane * 0.99f);
        }
            
        float densityMultiplier = subscribedManager != null ? subscribedManager.DensityMultiplier : 1f;
        distantFogMaterial.SetVector(DistantFogDataId,new Vector4(
            startDistance,//  远景雾从多远开始
            Mathf.Max(distantFogDistanceDensity * densityMultiplier / DistantFogDensityReferenceDistance,0f),
            0f,
            Mathf.Max(distantFogHeightDensity * densityMultiplier,0f)));// 均匀附加到远景雾密度
        
        distantFogMaterial.SetColor(DistantFogColorId,ApplyRuntimeFogTint(distantFogColor));
        distantFogMaterial.SetVector(SunDirId,currentSunDirection);
        distantFogMaterial.SetColor(LightColorId,currentLightColor);
        distantFogMaterial.SetColor(AmbientLightColorId,currentAmbientLightColor);
        distantFogMaterial.SetVector(FogProtectionParamsId, new Vector4(
            onlyAffectSkyAndDistantClouds ? 1f : 0f,
            Mathf.Clamp01(protectSuperstormClouds),
            Mathf.Clamp01(stormOuterRimFogAmount),
            Mathf.Clamp01(nearNormalCloudFogMin)));
        distantFogMaterial.SetFloat(CloudFogFarDistanceId, Mathf.Max(cloudFogFarDistance, 10000f));

        if (distantMaterialSettingsDirty)
        {
            distantFogMaterial.SetFloat(LightDiffusionPowerId,lightDiffusionPower);
            distantFogMaterial.SetFloat(LightDiffusionIntensityId,lightDiffusionIntensity * distantFogDiffusionIntensity);
            distantFogMaterial.SetFloat(PhaseAnisotropyId,anisotropy);
            CoreUtils.SetKeyword(distantFogMaterial,"FOG_HG_PHASE",phaseMode == GlobalFogPhaseMode.HenyeyGreenstein);
            distantFogMaterial.renderQueue = distantFogRenderQueue;
            distantMaterialSettingsDirty = false;
        }

        float distantMeshSize = 50000f; //使用50000大小的巨大盒体
        
        //不用新建一个 GameObject，临时在世界里画一个巨大的远景雾 Mesh。
        //我要画的远景雾盒，在哪里、多大。
        distantFogMatrix = Matrix4x4.TRS(transform.position,Quaternion.identity,Vector3.one * distantMeshSize);
        Graphics.DrawMesh(meshFilter.sharedMesh,distantFogMatrix,distantFogMaterial,gameObject.layer); // 其他相机仍走透明队列
        lastDistantFogSubmissionFrame = Time.frameCount;
    }

    private void ReleaseDistantFogMaterial()
    {
        if (distantFogMaterial == null) return;
        if (Application.isPlaying) Destroy(distantFogMaterial);
        else DestroyImmediate(distantFogMaterial);
        distantFogMaterial = null;
    }

    private void OnDrawGizmosSelected()
    {
        if (enableUpdateModeOptions && updateMode == GlobalFogUpdateMode.WhenCameraIsInsideArea)
        {
            Gizmos.color = new Color(0.0f,1.0f,0.0f,0.75f);
            Gizmos.matrix = Matrix4x4.identity;
            Gizmos.DrawWireCube(updateModeBounds.center,updateModeBounds.size);
        }

        Gizmos.color = new Color(1.0f,1.0f,0.0f,0.75f);
        Gizmos.matrix = transform.localToWorldMatrix;
        Gizmos.DrawWireCube(Vector3.zero,Vector3.one);
    }
    
}
