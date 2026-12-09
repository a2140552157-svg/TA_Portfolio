using System;
using UnityEngine;
using UnityEngine.Rendering;

public enum GlobalFogBufferSizeMode
{
    [InspectorName("兼容模式")] Compatibility,
    [InspectorName("工程修正模式")] Project
}

[ExecuteAlways]
[DefaultExecutionOrder(-100)]
public class GlobalFogManager : MonoBehaviour
{
    private static readonly int FlipDepthTextureId = Shader.PropertyToID("VF2_FLIP_DEPTH_TEXTURE");
    private static GlobalFogManager instance;
    private static bool hasSearchedForInstance;

    [Header("主光与管理器")]
    [SerializeField, InspectorName("主管理器")] private bool mainManager = true;
    [SerializeField, InspectorName("主方向光")] private Light sun;
    [SerializeField, InspectorName("点光管理入口")] private MonoBehaviour pointLightManager;
    [SerializeField, InspectorName("雾洞管理入口")] private MonoBehaviour fogVoidManager;

    [Header("全局渲染")]
    [SerializeField, Range(1f, 8f), InspectorName("全局降采样")] private float downscaling = 1f;
    [SerializeField, Min(0.0001f), InspectorName("降采样边缘深度阈值")] private float downscalingEdgeDepthThreshold = 0.05f;
    [SerializeField, Range(0, 6), InspectorName("模糊次数")] private int blurPasses;
    [SerializeField, Range(1f, 8f), InspectorName("模糊降采样")] private float blurDownscaling = 1f;
    [SerializeField, Range(0.1f, 4f), InspectorName("模糊范围")] private float blurSpread = 1f;
    [SerializeField, InspectorName("模糊HDR")] private bool blurHdr = true;
    [SerializeField, InspectorName("模糊边缘保持")] private bool blurEdgePreserve = true;
    [SerializeField, Min(0.0001f), InspectorName("模糊边缘深度阈值")] private float blurEdgeDepthThreshold = 0.008f;
    [SerializeField, Range(0f, 0.2f), InspectorName("后处理抖动")]
    private float ditherStrength;
    [SerializeField,InspectorName("蓝噪声纹理")] private Texture2D blueNoiseTexture;
    

    [Header("迎光散射")]
    [SerializeField, Range(0f, 1f), InspectorName("散射强度")] private float scattering;
    [SerializeField, Min(0f), InspectorName("散射阈值")] private float scatteringThreshold;
    [SerializeField, Min(0f), InspectorName("散射亮度")] private float scatteringIntensity;
    [SerializeField, Range(0f, 1f), InspectorName("散射吸收")] private float scatteringAbsorption = 0.35f;
    [SerializeField, ColorUsage(false, true), InspectorName("散射颜色")] private Color scatteringTint = Color.white;
    [SerializeField, InspectorName("高质量散射")] private bool scatteringHighQuality;

    [Header("透明深度")]
    [SerializeField, InspectorName("包含透明层")] private LayerMask includeTransparent;
    [SerializeField, InspectorName("透明面剔除")] private CullMode transparentCullMode = CullMode.Back;
    [SerializeField, InspectorName("包含半透明层")] private LayerMask includeSemiTransparent;
    [SerializeField, Range(0f, 1f), InspectorName("Alpha裁切")] private float alphaCutOff;
    [SerializeField, InspectorName("翻转深度纹理")] private bool flipDepthTexture;
    
    [SerializeField,InspectorName("缓冲尺寸模式")] private GlobalFogBufferSizeMode bufferSizeMode = GlobalFogBufferSizeMode.Project;

    private UnityEngine.Object runtimeEnvironmentSource;
    private Light runtimeSun;
    private bool hasRuntimeEnvironment;
    private Color runtimeAmbientColor = Color.black;
    private Color runtimeFogTint = Color.white;
    private float runtimeDensityMultiplier = 1f;
    private float runtimeBrightnessMultiplier = 1f;
    private float runtimeMultipleScatteringMultiplier = 1f;
    
    
    public static GlobalFogManager Instance
    {
        get
        {
            if (instance == null && !hasSearchedForInstance) SelectActiveManager();
            return instance;
        }
    }

    public event Action SettingsChanged;

    public Light Sun => hasRuntimeEnvironment && runtimeSun != null ? runtimeSun : sun;
    public Color AmbientColor => hasRuntimeEnvironment ? runtimeAmbientColor : RenderSettings.ambientLight * RenderSettings.ambientIntensity;
    public Color FogTint => hasRuntimeEnvironment ? runtimeFogTint : Color.white;
    public float DensityMultiplier => hasRuntimeEnvironment ? runtimeDensityMultiplier : 1f;
    public float BrightnessMultiplier => hasRuntimeEnvironment ? runtimeBrightnessMultiplier : 1f;
    public float MultipleScatteringMultiplier => hasRuntimeEnvironment ? runtimeMultipleScatteringMultiplier : 1f;
    public bool IsMainManager => instance == this;
    public MonoBehaviour PointLightManager => pointLightManager;
    public MonoBehaviour FogVoidManager => fogVoidManager;
    public float Downscaling => downscaling;
    public float DownscalingEdgeDepthThreshold => downscalingEdgeDepthThreshold;
    public int BlurPasses => blurPasses;
    public float BlurDownscaling => blurDownscaling;
    public float BlurSpread => blurSpread;
    public bool BlurHdr => blurHdr;
    public bool BlurEdgePreserve => blurEdgePreserve;
    public float BlurEdgeDepthThreshold => blurEdgeDepthThreshold;
    public float DitherStrength => ditherStrength;
    public float Scattering => scattering;
    public float ScatteringThreshold => scatteringThreshold;
    public float ScatteringIntensity => scatteringIntensity;
    public float ScatteringAbsorption => scatteringAbsorption;
    public Color ScatteringTint => scatteringTint;
    public bool ScatteringHighQuality => scatteringHighQuality;
    public LayerMask IncludeTransparent => includeTransparent;
    public CullMode TransparentCullMode => transparentCullMode;
    public LayerMask IncludeSemiTransparent => includeSemiTransparent;
    public float AlphaCutOff => alphaCutOff;
    public bool FlipDepthTexture => flipDepthTexture;
    public bool RequiresRendererFeature => downscaling > 1f || blurPasses > 0 || scattering > 0f;
    public GlobalFogBufferSizeMode BufferSizeMode => bufferSizeMode;
    
    public bool BlurHDR => blurHdr;
    public Texture2D BlueNoiseTexture => blueNoiseTexture;
    
    //Compatibility：LightBuffer 高度也使用相机宽度计算，保持正方形缓冲
    // Project：宽度用 cameraWidth，高度用 cameraHeight
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        instance = null;
        hasSearchedForInstance = false;
    }

    private void OnEnable()
    {
        ValidateSettings();
        RegisterManager();
        ApplyGlobalSettings();
    }

    private void OnDisable()
    {
        if (instance != this) return;
        instance = null;
        hasSearchedForInstance = false;
        SelectActiveManager();
        if (instance != null) instance.ApplyGlobalSettings();
        else Shader.SetGlobalInt(FlipDepthTextureId, 0);
    }

    private void OnValidate()
    {
        ValidateSettings();
        RegisterManager();
        ApplyGlobalSettings();
        SettingsChanged?.Invoke();
    }

    public void NotifySettingsChanged()
    {
        ValidateSettings();
        ApplyGlobalSettings();
        SettingsChanged?.Invoke();
    }

    public void SetRuntimeEnvironment(UnityEngine.Object source,Light activeLight,Color ambientColor,
        Color fogTint,float densityMultiplier,float brightnessMultiplier,float multipleScatteringMultiplier)
    {
        if(source == null) return;
        runtimeEnvironmentSource = source;
        runtimeSun = activeLight;
        runtimeAmbientColor = ClampColor(ambientColor);
        runtimeFogTint = ClampColor(fogTint);
        runtimeDensityMultiplier = Mathf.Max(0f,densityMultiplier);
        runtimeBrightnessMultiplier = Mathf.Max(0f,brightnessMultiplier);
        runtimeMultipleScatteringMultiplier = Mathf.Clamp01(multipleScatteringMultiplier);
        hasRuntimeEnvironment = true;
    }

    public void ClearRuntimeEnvironment(UnityEngine.Object source)
    {
        if(source == null || runtimeEnvironmentSource != source) return;
        runtimeEnvironmentSource = null;
        runtimeSun = null;
        hasRuntimeEnvironment = false;
        runtimeAmbientColor = Color.black;
        runtimeFogTint = Color.white;
        runtimeDensityMultiplier = 1f;
        runtimeBrightnessMultiplier = 1f;
        runtimeMultipleScatteringMultiplier = 1f;
    }

    private static Color ClampColor(Color value)
    {
        return new Color(Mathf.Max(0f,value.r),Mathf.Max(0f,value.g),Mathf.Max(0f,value.b),Mathf.Clamp01(value.a));
    }

    private void RegisterManager()
    {
        if (!isActiveAndEnabled) return;
        hasSearchedForInstance = true;
        if (instance == this && !mainManager)
        {
            instance = null;
            hasSearchedForInstance = false;
            SelectActiveManager();
            return;
        }

        if (instance == null || instance == this || mainManager && !instance.mainManager)
        {
            instance = this;
            return;
        }

        if (mainManager && instance.mainManager)
        {
            Debug.LogWarning("场景中存在多个启用的主 GlobalFogManager，只会使用先注册的实例。", this);
        }
    }

    private static void SelectActiveManager()
    {
        hasSearchedForInstance = true;
        GlobalFogManager[] managers = FindObjectsOfType<GlobalFogManager>(true);
        GlobalFogManager fallback = null;
        for (int index = 0; index < managers.Length; index++)
        {
            GlobalFogManager current = managers[index];
            if (current == null || !current.isActiveAndEnabled) continue;
            if (fallback == null) fallback = current;
            if (!current.mainManager) continue;
            instance = current;
            return;
        }

        instance = fallback;
    }

    private void ValidateSettings()
    {
        downscaling = Mathf.Clamp(downscaling, 1f, 8f);
        downscalingEdgeDepthThreshold = Mathf.Max(downscalingEdgeDepthThreshold, 0.0001f);
        blurPasses = Mathf.Clamp(blurPasses, 0, 6);
        blurDownscaling = Mathf.Clamp(blurDownscaling, 1f, 8f);
        blurSpread = Mathf.Clamp(blurSpread, 0.1f, 4f);
        blurEdgeDepthThreshold = Mathf.Max(blurEdgeDepthThreshold, 0.0001f);
        ditherStrength = Mathf.Clamp(ditherStrength, 0f, 0.2f);
        scattering = Mathf.Clamp01(scattering);
        scatteringThreshold = Mathf.Max(scatteringThreshold, 0f);
        scatteringIntensity = Mathf.Max(scatteringIntensity, 0f);
        scatteringAbsorption = Mathf.Clamp01(scatteringAbsorption);
        alphaCutOff = Mathf.Clamp01(alphaCutOff);
    }

    private void ApplyGlobalSettings()
    {
        if (instance != this) return;
        Shader.SetGlobalInt(FlipDepthTextureId, flipDepthTexture ? 1 : 0);
    }
}
