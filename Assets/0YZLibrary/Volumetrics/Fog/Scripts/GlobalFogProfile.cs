using System;
using UnityEngine;

[CreateAssetMenu(menuName = "Global Volumetric Fog/Fog Profile", fileName = "GlobalFogProfile", order = 1001)]
public class GlobalFogProfile : ScriptableObject
{
    public event Action SettingsChanged;

    [Header("渲染")]
    [Range(0, 5000)] public int renderQueue = 3100;
    public int sortingLayerId;
    public int sortingOrder;
    [Range(1, 16)] public int raymarchQuality = 6;
    [Min(0.1f)] public float raymarchMinStep = 0.1f;

    [Header("密度与形状")]
    public GlobalFogShape shape = GlobalFogShape.Box;
    [Min(0.01f)] public float maxDistance = 1000f;
    [Range(0f, 1f)] public float maxDistanceFallOff = 0.1f;
    [Min(0f)] public float density = 0.05f;
    [ColorUsage(true, true)] public Color fogColor = new Color(0.75f, 0.82f, 0.9f, 1f);
    [Range(0f, 1f)] public float border = 0.05f;
    [Min(0f)] public float distance;
    [Range(0f, 1f)] public float distanceFallOff = 0.93f;
    public float verticalOffset;

    [Header("基础噪声")]
    public bool constantDensity;
    public Texture2D noiseTexture;
    [Min(0.01f)] public float noiseScale = 20f;
    [Range(0f, 3f)] public float noiseStrength = 1f;
    [Min(0f)] public float noiseFinalMultiplier = 1f;
    [Min(0f)] public float turbulence = 0.15f;
    public Vector3 windDirection = new Vector3(0.01f, 0f, 0f);
    public GlobalFogNoiseSize noiseTextureOptimizedSize = GlobalFogNoiseSize.Size256;

    [Header("3D细节噪声")]
    public bool useDetailNoise;
    public Texture3D detailTexture;
    [Min(0.01f)] public float detailScale = 0.25f;
    [Range(0f, 1f)] public float detailStrength = 0.4f;
    [Range(-1f, 1f)] public float detailOffset = -0.9f;
    public bool useCustomDetailNoiseWindDirection = true;
    public Vector3 detailNoiseWindDirection = new Vector3(0.004f, -0.0075f, 0f);

    [Header("噪声光照")]
    [ColorUsage(false, true)] public Color specularColor = new Color(1f, 1f, 0.8f, 1f);
    [Range(0f, 1f)] public float specularThreshold = 0.6f;
    [Range(0f, 1f)] public float specularIntensity = 0.15f;

    [Header("高度与近远渐变")]
    [InspectorName("启用近远变色")] public bool useDepthGradient;
    [ColorUsage(false), InspectorName("近处雾色倍率")] public Color depthNearColor = Color.white;
    [ColorUsage(false), InspectorName("远处雾色倍率")] public Color depthFarColor = new Color(0.59119487f,0.59119487f,0.59119487f,1f);
    [Min(0f), InspectorName("变色完成的水平距离")] public float depthGradientMaxDistance = 1000f;
    [InspectorName("启用高度密度衰减")] public bool useHeightGradient;
    [Min(0.01f), InspectorName("高度衰减指数")] public float heightFadePower = 0.5f;

    [Header("颜色与光照")]
    public GlobalFogLightFallbackMode lightFallbackMode = GlobalFogLightFallbackMode.Compatibility;
    public Vector3 sunDirection = Vector3.up;
    [ColorUsage(false, true)] public Color sunColor = new Color(0f, 0.9568f, 0.8392f, 1f);
    [Min(0f)] public float sunIntensity = 1f;
    [Min(0f)] public float brightness = 1f;
    [Min(0f)] public float ambientLightMultiplier = 1f;
    [Range(0f, 2f)] public float deepObscurance = 0.5f;
    [Range(0f, 2f)] public float lightDiffusionIntensity = 0.4f;
    [Min(0.01f)] public float lightDiffusionPower = 32f;
    public GlobalFogPhaseMode phaseMode = GlobalFogPhaseMode.Compatibility;

    [Range(-0.85f, 0.85f)]
    public float anisotropy = 0.5f;
    [Range(0f, 1f)] public float fadeAlpha = 1f;

    [Header("近似多重散射")]
    [InspectorName("启用近似多重散射")] public bool enableMultipleScattering;
    [Range(0f, 1f), InspectorName("近似多重散射强度")] public float multipleScatteringIntensity = 0.35f;

    [Header("主光阴影")]
    public bool receiveShadows = true;
    [Range(0f, 1f)] public float shadowIntensity = 1f;
    [Range(0f, 1f)] public float shadowCancellation;
    [Min(0f)] public float shadowMaxDistance = 200f;
    public bool useMainLightCookie = true;

    [Header("远景指数雾")]
    public bool enableDistantFog = true;
    [Min(0f)] public float distantFogStartDistance = 1000f;
    [Min(0f)] public float distantFogDistanceDensity = 0.5f;
    [Min(0f), InspectorName("远景雾密度增量")] public float distantFogHeightDensity = 0.5f;
    [ColorUsage(false, true)] public Color distantFogColor = new Color(0.358f, 0.358f, 0.358f, 1f);
    [Range(0f, 1f)] public float distantFogDiffusionIntensity = 0.4f;
    [Range(0, 5000)] public int distantFogRenderQueue = 2890;

    [Header("遮挡保护（仅挡远景体积云）")]
    [InspectorName("仅作用于天空与远景云（不遮挡近景物体）")] public bool onlyAffectSkyAndDistantClouds = true;
    [Range(0f, 1f), InspectorName("保护近景风暴云不被雾遮挡")] public float protectSuperstormClouds = 1f;
    [Range(0f, 1f), InspectorName("风暴外圈吃雾程度")] public float stormOuterRimFogAmount = 0.55f;
    [Range(0f, 1f), InspectorName("近处普通云最小吃雾")] public float nearNormalCloudFogMin = 0.14f;
    [Min(10000f), InspectorName("普通云雾渐浓最远距离（米）")] public float cloudFogFarDistance = 96000f;
    
    [SerializeField,Min(0f),InspectorName("光线步进扰动")] private float jittering = 0.5f;
    [SerializeField,Range(0f,2f),InspectorName("主雾颜色抖动")] private float dithering = 1f;
    [SerializeField,InspectorName("使用蓝噪声步进扰动")] private bool useBlueNoiseJitter;

    public float Jittering => Mathf.Max(0f,jittering);
    public float Dithering => Mathf.Clamp(dithering,0f,2f);
    public bool UseBlueNoiseJitter => useBlueNoiseJitter;
    

    private void OnEnable()
    {
        ValidateSettings();
    }

    private void OnValidate()
    {
        ValidateSettings();
        SettingsChanged?.Invoke();
    }

    public void NotifySettingsChanged()
    {
        ValidateSettings();
        SettingsChanged?.Invoke();
    }

    public void ValidateSettings()
    {
        renderQueue = Mathf.Clamp(renderQueue, 0, 5000);
        distantFogRenderQueue = Mathf.Clamp(distantFogRenderQueue, 0, 5000);
        raymarchQuality = Mathf.Clamp(raymarchQuality, 1, 16);
        raymarchMinStep = Mathf.Max(raymarchMinStep, 0.1f);
        maxDistance = Mathf.Max(maxDistance, 0.01f);
        maxDistanceFallOff = Mathf.Clamp01(maxDistanceFallOff);
        density = Mathf.Max(density, 0f);
        border = Mathf.Clamp01(border);
        distance = Mathf.Max(distance, 0f);
        distanceFallOff = Mathf.Clamp01(distanceFallOff);
        noiseScale = Mathf.Max(noiseScale, 0.01f);
        noiseStrength = Mathf.Max(noiseStrength, 0f);
        noiseFinalMultiplier = Mathf.Max(noiseFinalMultiplier, 0f);
        turbulence = Mathf.Max(turbulence, 0f);
        detailScale = Mathf.Max(detailScale, 0.01f);
        detailStrength = Mathf.Clamp01(detailStrength);
        specularThreshold = Mathf.Clamp01(specularThreshold);
        specularIntensity = Mathf.Clamp01(specularIntensity);
        depthGradientMaxDistance = Mathf.Max(depthGradientMaxDistance, 0f);
        heightFadePower = Mathf.Max(heightFadePower,0.01f);
        sunIntensity = Mathf.Max(sunIntensity, 0f);
        brightness = Mathf.Max(brightness, 0f);
        ambientLightMultiplier = Mathf.Max(ambientLightMultiplier, 0f);
        deepObscurance = Mathf.Max(deepObscurance, 0f);
        lightDiffusionIntensity = Mathf.Max(lightDiffusionIntensity, 0f);
        lightDiffusionPower = Mathf.Max(lightDiffusionPower, 0.01f);
        fadeAlpha = Mathf.Clamp01(fadeAlpha);
        shadowIntensity = Mathf.Clamp01(shadowIntensity);
        shadowCancellation = Mathf.Clamp01(shadowCancellation);
        shadowMaxDistance = Mathf.Max(shadowMaxDistance, 0f);
        distantFogStartDistance = Mathf.Max(distantFogStartDistance, 0f);
        distantFogDistanceDensity = Mathf.Max(distantFogDistanceDensity, 0f);
        distantFogHeightDensity = Mathf.Max(distantFogHeightDensity, 0f);
        distantFogDiffusionIntensity = Mathf.Max(distantFogDiffusionIntensity, 0f);
        jittering = Mathf.Max(jittering,0f);
        dithering = Mathf.Clamp(dithering,0f,2f);
        anisotropy = Mathf.Clamp(anisotropy, -0.85f, 0.85f);
        multipleScatteringIntensity = Mathf.Clamp01(multipleScatteringIntensity);
        protectSuperstormClouds = Mathf.Clamp01(protectSuperstormClouds);
        stormOuterRimFogAmount = Mathf.Clamp01(stormOuterRimFogAmount);
        nearNormalCloudFogMin = Mathf.Clamp01(nearNormalCloudFogMin);
        cloudFogFarDistance = Mathf.Max(cloudFogFarDistance, 10000f);
    }
}
