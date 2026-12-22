using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// 星铁爆发冲击帧屏幕后处理 Volume 组件：
/// - 径向 Directional Scratch UV 扭曲（圆环高频锯齿 + 场景物体同步撕裂）
/// - 光束侧边切向锯齿扰动
/// - 冲击帧黑白高反差 / 可选反色闪帧 / 轻量径向冲击模糊
/// 可独立通过 Global/Local Volume 调节，也可由 BurstSequenceController 时间轴直接驱动强度曲线。
/// </summary>
[Serializable, VolumeComponentMenuForRenderPipeline("Custom/Burst Impact Frame", typeof(UniversalRenderPipeline))]
public sealed class BurstImpactVolumeComponent : VolumeComponent, IPostProcessComponent
{
    [Header("Master Control")]
    [Tooltip("冲击帧整体混合强度（0=完全跳过 Pass，零性能开销）")]
    public ClampedFloatParameter intensity = new ClampedFloatParameter(0f, 0f, 1f);

    [Tooltip("扭曲与拉丝强度独立倍率（可让第1帧纯黑白，第2帧再爆出锯齿拉丝）")]
    public ClampedFloatParameter warpIntensity = new ClampedFloatParameter(1f, 0f, 1f);

    [Tooltip("默认爆心屏幕 UV 位置（由 BurstSequenceController 驱动时会自动追踪物体投影中心）")]
    public Vector2Parameter centerUV = new Vector2Parameter(new Vector2(0.5f, 0.5f));

    [Header("Directional Scratch Warp")]
    [Tooltip("拖入 Directional Scratch 等横向拉丝噪声贴图；留空则自动启用无缝程序化拉丝噪声")]
    public TextureParameter scratchTexture = new TextureParameter(null);

    [Tooltip("圆环与场景边缘的径向拉丝扭曲强度")]
    public ClampedFloatParameter radialWarpStrength = new ClampedFloatParameter(0.055f, 0f, 0.25f);

    [Tooltip("放射光束侧边的锯齿化扰动强度")]
    public ClampedFloatParameter beamEdgeJagged = new ClampedFloatParameter(0.022f, 0f, 0.12f);

    [Tooltip("360° 锯齿角向密度（Shader 内部自动取整保证零接缝）")]
    public ClampedFloatParameter angularTiling = new ClampedFloatParameter(3f, 1f, 12f);

    [Tooltip("径向拉丝拉伸密度")]
    public ClampedFloatParameter radialTiling = new ClampedFloatParameter(2.0f, 0.2f, 12f);

    [Tooltip("锯齿尖锐度（越大尖刺越细越脆）")]
    public ClampedFloatParameter spikeSharpness = new ClampedFloatParameter(1.35f, 0.5f, 4.0f);

    [Tooltip("横屏平面 Directional Noise 混合比（0=纯极坐标径向，1=纯横屏扫描拉丝）")]
    public ClampedFloatParameter planarDirectionalMix = new ClampedFloatParameter(0f, 0f, 1f);

    [Tooltip("爆心保护半径（防止正中心纯白光核被扯碎）")]
    public ClampedFloatParameter innerProtectRadius = new ClampedFloatParameter(0.07f, 0f, 0.5f);

    [Tooltip("爆心保护过渡羽化宽度")]
    public ClampedFloatParameter innerProtectSoftness = new ClampedFloatParameter(0.12f, 0.01f, 0.5f);

    [Header("Kinetic Motion And Chromatic")]
    [Tooltip("外圈径向速度模糊（0=跳过模糊仅 1 次主采样）")]
    public ClampedFloatParameter radialBlurStrength = new ClampedFloatParameter(0.025f, 0f, 0.15f);

    [Tooltip("日漫作画抽帧抖动频率（Hz，0=静止）")]
    public ClampedFloatParameter flickerFPS = new ClampedFloatParameter(18f, 0f, 60f);

    [Tooltip("可选径向色散撕裂强度（纯黑白冲击帧可留 0）")]
    public ClampedFloatParameter chromaticSplit = new ClampedFloatParameter(0f, 0f, 0.04f);

    [Header("Impact Frame Monochrome And Flash")]
    [Tooltip("全屏去饱和度（1=图一/图二黑白银白冲击帧）")]
    public ClampedFloatParameter desaturate = new ClampedFloatParameter(1f, 0f, 1f);

    [Tooltip("黑白高反差对比度")]
    public ClampedFloatParameter contrast = new ClampedFloatParameter(1.45f, 0.5f, 3.5f);

    [Tooltip("对比度中灰支点")]
    public ClampedFloatParameter contrastPivot = new ClampedFloatParameter(0.32f, 0.05f, 0.8f);

    [Tooltip("冲击帧曝光增益")]
    public ClampedFloatParameter exposure = new ClampedFloatParameter(1.22f, 0.2f, 3.0f);

    [Tooltip("1~2 帧黑白反色闪爆强度")]
    public ClampedFloatParameter invertFlash = new ClampedFloatParameter(0f, 0f, 1f);

    [Tooltip("爆心纯白过曝压迫感增益")]
    public ClampedFloatParameter coreFlashBoost = new ClampedFloatParameter(0.20f, 0f, 2.0f);

    [Tooltip("冲击帧色调染色（纯黑白保持白色）")]
    public ColorParameter tintColor = new ColorParameter(Color.white, false, false, true);

    public bool IsActive() => intensity.value > 0.001f;
    public bool IsTileCompatible() => false;
}

/// <summary>
/// 零 GC 静态数据桥：让 BurstSequenceController 时间轴直接驱动 URP 后处理，
/// 支持 Scene View 与 Game View 各自实时把爆发物体世界坐标投影为精准屏幕爆心 UV。
/// </summary>
public static class BurstImpactOverrideState
{
    public struct EndExplosionFramesSettings
    {
        public bool active, coverAspect;
        public float opacity, brightness, contrast, zoomScale;
        public Vector2 jitterUV;
        public Texture frameTexture;
    }

    private static UnityEngine.Object endExplosionFramesOwner;
    private static EndExplosionFramesSettings currentEndExplosionFrames;
    public static bool HasActiveEndExplosionFrames => endExplosionFramesOwner && currentEndExplosionFrames.active &&
        currentEndExplosionFrames.opacity > 0.001f && currentEndExplosionFrames.frameTexture;
    public static EndExplosionFramesSettings CurrentEndExplosionFrames => currentEndExplosionFrames;

    public static void SetEndExplosionFrames(UnityEngine.Object owner, in EndExplosionFramesSettings settings)
    {
        endExplosionFramesOwner = owner;
        currentEndExplosionFrames = settings;
    }

    public static void ClearEndExplosionFrames(UnityEngine.Object owner)
    {
        if (endExplosionFramesOwner != owner) return;
        endExplosionFramesOwner = null;
        currentEndExplosionFrames = default;
    }

    public struct EndExposureSettings
    {
        public bool active, trackMeteorBottom;
        public float progress, whiteoutProgress;
        public Vector3 meteorCenterWS;
        public float meteorRadius, bottomRadiusRatio;
        public Vector2 centerOffsetUV, fallbackCenterUV;
        public float curRadius, coreRadius, widthScale, upwardBias;
        public float exposureBoost, radialBlurStrength, radialHighlightBias;
        public float rayStrength, rayCount, raySharpness, rayTime;
        public float coreGlow, midGlow, outerGlow;
        public float whiteoutStrength, maxHdrClamp;
        public Color coreColor, midColor, outerColor;
    }

    private static UnityEngine.Object endExposureOwner;
    private static EndExposureSettings currentEndExposure;
    public static bool HasActiveEndExposure => endExposureOwner && currentEndExposure.active && currentEndExposure.progress > 0.0005f;
    public static EndExposureSettings CurrentEndExposure => currentEndExposure;

    public static void SetEndExposure(UnityEngine.Object owner, in EndExposureSettings settings)
    {
        endExposureOwner = owner;
        currentEndExposure = settings;
    }

    public static void ClearEndExposure(UnityEngine.Object owner)
    {
        if (endExposureOwner != owner) return;
        endExposureOwner = null;
        currentEndExposure = default;
    }

    public struct ImpactFrame6Settings
    {
        public bool active, useWorldOrigin, twoToneOnly;
        public float masterIntensity;
        public int frameIndex;
        public Vector3 worldOrigin;
        public Vector2 fallbackCenterUV;
        public Texture scratchTexture;
        public Color darkColor, midColor, lightColor;
        public float lowThreshold, highThreshold, edgeSoftness;
        public float lumaContrast, thresholdBias, coreFocusBoost;
        public float edgeInkStrength, brushNoiseStrength;
        public float slashIntensity, slashCount, slashSharpness, slashSeed;
        public float slashMode, coreBurstRadius, coreBurstStrength;
        public float zoomPunch, jitterX, jitterY;
    }

    private static UnityEngine.Object impactFrame6Owner;
    private static ImpactFrame6Settings currentImpactFrame6;
    public static bool HasActiveImpactFrame6 => impactFrame6Owner && currentImpactFrame6.active && currentImpactFrame6.masterIntensity > 0.001f;
    public static ImpactFrame6Settings CurrentImpactFrame6 => currentImpactFrame6;

    public static void SetImpactFrame6(UnityEngine.Object owner, in ImpactFrame6Settings settings)
    {
        impactFrame6Owner = owner;
        currentImpactFrame6 = settings;
    }

    public static void ClearImpactFrame6(UnityEngine.Object owner)
    {
        if (impactFrame6Owner != owner) return;
        impactFrame6Owner = null;
        currentImpactFrame6 = default;
    }

    public struct Settings
    {
        public bool active;
        public bool useVolumeStyle;
        public float masterIntensity;
        public float warpIntensity;

        public bool useTimelineClock;
        public float timelineTime;

        public bool useWorldOrigin;
        public Vector3 worldOrigin;
        public Vector2 fallbackCenterUV;

        public Texture scratchTexture;
        public float radialWarpStrength;
        public float beamEdgeJagged;
        public float angularTiling;
        public float radialTiling;
        public float spikeSharpness;
        public float planarDirectionalMix;
        public float innerProtectRadius;
        public float innerProtectSoftness;

        public float radialBlurStrength;
        public float flickerFPS;
        public float chromaticSplit;

        public float desaturate;
        public float contrast;
        public float contrastPivot;
        public float exposure;
        public float invertFlash;
        public float coreFlashBoost;
        public Color tintColor;
    }

    public struct BlackHoleSettings
    {
        internal float rainPostInfluence;
        public bool active;
        public float masterIntensity;
        public float warmSurgeIntensity;
        public float normalizedTime;
        public float timelineTime;

        public bool useWorldOrigin;
        public Vector3 worldOrigin;
        public Vector2 fallbackCenterUV;

        // #2 径向动态模糊 + 边缘 RGB 色散
        public float radialBlurStrength;
        public float chromaticSplit;
        public float innerProtectRadius;
        public float innerProtectSoftness;

        // #3 动态压迫暗角 + 曝光 / 暖金环境漫射
        public float vignetteStrength;
        public float vignetteStart;
        public float vignetteSoftness;
        public Color vignetteColor;
        public float exposureBoost;
        public float warmWashIntensity;
        public float coreGlowBoost;
        public Color warmWashColor;

        // #4 屏幕空间高频微震 + 镜头广角脉冲
        public float shakeAmplitude;
        public float shakeFrequency;
        public float shakeDecay;
        public float lensPunchStrength;

        // #5 极速径向撕裂（方案 A：菱形角 + 复用 _ScratchTex + 零 pow 尖化）
        public Texture tearScratchTexture;
        public float radialTearStrength;
        public float tearAngularTiling;
        public float tearSharpness;
        public float tearFlickerFPS;

        // #6 复用扩展：高温热浪空气畸变 + 灼烧对比度 + 横向电影炫光 + 高温胶片颗粒（默认 0，零影响黑洞轨道）
        public float heatHazeStrength;
        public float heatWaveFrequency;
        public float heatWaveSpeed;
        public float heatLocalFocus;
        public float contrastBoost;
        public float anamorphicFlareStrength;
        public float filmGrainStrength;
    }

    public struct SpaceCollapseSettings
    {
        public bool active;
        public float masterIntensity;
        public float timelineTime;

        public bool useWorldOrigin;
        public Vector3 worldOrigin;
        public Vector2 fallbackCenterUV;

        public float pullStrength;
        public float collapseRadius;
        public float swirlStrength;
        public float rippleAmplitude;
        public float rippleFrequency;
        public float rippleSpeed;
        public float stretchBlurStrength;
        public float chromaticSplit;
        public float instabilityFlicker;
        public float shakeAmplitude;
        public float shakeFrequency;
        public float vignetteStrength;
        public Color vignetteTint;
    }

    private static UnityEngine.Object activeOwner;
    private static Settings current;

    private static UnityEngine.Object blackHoleOwner;
    private static BlackHoleSettings currentBlackHole;

    private static UnityEngine.Object meteorPostOwner;
    private static BlackHoleSettings currentMeteorPost;

    private static UnityEngine.Object spaceCollapseOwner;
    private static SpaceCollapseSettings currentSpaceCollapse;

    public static bool HasActiveOverride => current.active && current.masterIntensity > 0.001f;
    public static Settings Current => current;

    public static bool HasActiveBlackHole => currentBlackHole.active && (currentBlackHole.masterIntensity > 0.001f || currentBlackHole.warmSurgeIntensity > 0.001f);
    public static BlackHoleSettings CurrentBlackHole => currentBlackHole;

    public static bool HasActiveMeteorPost => currentMeteorPost.active && (currentMeteorPost.masterIntensity > 0.001f || currentMeteorPost.warmSurgeIntensity > 0.001f);
    public static BlackHoleSettings CurrentMeteorPost => currentMeteorPost;

    public static bool HasActiveSpaceCollapse => currentSpaceCollapse.active && currentSpaceCollapse.masterIntensity > 0.001f;
    public static SpaceCollapseSettings CurrentSpaceCollapse => currentSpaceCollapse;

    public static void Set(UnityEngine.Object owner, in Settings settings)
    {
        activeOwner = owner;
        current = settings;
    }

    public static void Clear(UnityEngine.Object owner)
    {
        if (ReferenceEquals(activeOwner, owner) || activeOwner == null)
        {
            activeOwner = null;
            current.active = false;
            current.masterIntensity = 0f;
            current.warpIntensity = 0f;
        }
    }

    public static void SetBlackHole(UnityEngine.Object owner, in BlackHoleSettings settings)
    {
        blackHoleOwner = owner;
        currentBlackHole = settings;
    }

    public static void ClearBlackHole(UnityEngine.Object owner)
    {
        if (ReferenceEquals(blackHoleOwner, owner) || blackHoleOwner == null)
        {
            blackHoleOwner = null;
            currentBlackHole.active = false;
            currentBlackHole.masterIntensity = 0f;
            currentBlackHole.warmSurgeIntensity = 0f;
        }
    }

    public static void SetMeteorPost(UnityEngine.Object owner, in BlackHoleSettings settings)
    {
        meteorPostOwner = owner;
        currentMeteorPost = settings;
    }

    public static void ClearMeteorPost(UnityEngine.Object owner)
    {
        if (ReferenceEquals(meteorPostOwner, owner) || meteorPostOwner == null)
        {
            meteorPostOwner = null;
            currentMeteorPost.active = false;
            currentMeteorPost.masterIntensity = 0f;
            currentMeteorPost.warmSurgeIntensity = 0f;
        }
    }

    public static void SetSpaceCollapse(UnityEngine.Object owner, in SpaceCollapseSettings settings)
    {
        spaceCollapseOwner = owner;
        currentSpaceCollapse = settings;
    }

    public static void ClearSpaceCollapse(UnityEngine.Object owner)
    {
        if (ReferenceEquals(spaceCollapseOwner, owner) || spaceCollapseOwner == null)
        {
            spaceCollapseOwner = null;
            currentSpaceCollapse.active = false;
            currentSpaceCollapse.masterIntensity = 0f;
        }
    }
}
