using System;
using System.Collections.Generic;
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

public sealed partial class BurstSequenceController
{
    public enum LayerKind
    {
        ChargeFlash,
        OuterPurpleMist,
        HollowStarImplosion,
        BurstShockwaveRing,
        BurstLightBeams,
        BurstImplosionParticles,
        BurstRedSquareParticles,
        BurstEnergyCrackles,
        BurstBlackVoidBlast,
        BurstChromaticStreaks,
        VortexSuctionFog
    }

    [Serializable]
    public sealed class LayerTrack
    {
        public string label;
        public LayerKind kind;
        public Renderer targetRenderer;
        public bool enabled = true;
        public float startTime = 0f;
        public float endTime = 1f;
        public AnimationCurve valueCurve = AnimationCurve.Linear(0f, 0f, 1f, 1f);
        public bool hideOutsideWindow = true;

        [Tooltip("仅对支持 _EndFadeOut 的层生效（如 HollowStarImplosion / BurstLightBeams），<=0 使用材质原值")]
        [Range(0f, 0.5f)]
        public float overrideEndFadeOut = 0f;
    }

    [Serializable]
    public sealed class ImpactPostTrack
    {
        public bool enabled = true;
        public float startTime = 1.06f;
        public float endTime = 1.38f;

        [Tooltip("冲击帧整体强度曲线（控制黑白高反差与整体显隐）")]
        public AnimationCurve intensityCurve = new AnimationCurve(
            new Keyframe(0.00f, 0.00f),
            new Keyframe(0.08f, 1.00f),
            new Keyframe(0.84f, 1.00f),
            new Keyframe(1.00f, 0.00f)
        );

        [Tooltip("Directional Scratch 锯齿拉丝扭曲曲线（可稍晚于黑白抬起，还原图一纯黑白 -> 图二锯齿拉丝）")]
        public AnimationCurve warpCurve = new AnimationCurve(
            new Keyframe(0.00f, 0.00f),
            new Keyframe(0.22f, 0.00f),
            new Keyframe(0.36f, 1.00f),
            new Keyframe(0.88f, 0.85f),
            new Keyframe(1.00f, 0.00f)
        );

        [Tooltip("自动把当前爆发父物体的世界坐标投影到屏幕 UV 作为径向爆心（Scene/Game 双视口同步）")]
        public bool followControllerCenter = true;

        [Tooltip("勾选后样式参数直接读取场景 Volume 里的 BurstImpactVolumeComponent，本轨仅驱动强度曲线")]
        public bool useVolumeStyle = false;

        [Tooltip("拖入 Directional Scratch 横向拉丝噪声贴图；留空则使用 Renderer Feature 默认贴图或无缝程序化噪声")]
        public Texture2D scratchTexture;

        [Header("Directional Scratch Warp")]
        [Range(0f, 0.25f)] public float radialWarpStrength = 0.055f;
        [Range(0f, 0.12f)] public float beamEdgeJagged = 0.022f;
        [Range(1f, 12f)] public float angularTiling = 3f;
        [Range(0.2f, 12f)] public float radialTiling = 2.0f;
        [Range(0.5f, 4f)] public float spikeSharpness = 1.35f;
        [Range(0f, 1f)] public float planarDirectionalMix = 0f;
        [Range(0f, 0.5f)] public float innerProtectRadius = 0.07f;
        [Range(0.01f, 0.5f)] public float innerProtectSoftness = 0.12f;

        [Header("Motion And Impact Monochrome")]
        [Range(0f, 0.15f)] public float radialBlurStrength = 0.025f;
        [Range(0f, 60f)] public float flickerFPS = 18f;
        [Range(0f, 0.04f)] public float chromaticSplit = 0f;
        [Range(0f, 1f)] public float desaturate = 1f;
        [Range(0.5f, 3.5f)] public float contrast = 1.45f;
        [Range(0.05f, 0.8f)] public float contrastPivot = 0.32f;
        [Range(0.2f, 3f)] public float exposure = 1.22f;
        [Range(0f, 1f)] public float invertFlash = 0f;
        [Range(0f, 2f)] public float coreFlashBoost = 0.20f;
        public Color tintColor = Color.white;
    }

    [Serializable]
    public sealed class BlackHolePostTrack
    {
        public bool enabled = true;
        public float startTime = 1.18f;
        public float endTime = 1.70f;

        [Tooltip("镜头整体冲击强度曲线（控制径向模糊、RGB色散、深暗角压迫、微震与广角脉冲包络）")]
        public AnimationCurve intensityCurve = new AnimationCurve(
            new Keyframe(0.00f, 0.00f),
            new Keyframe(0.04f, 1.00f),
            new Keyframe(0.36f, 0.92f),
            new Keyframe(0.72f, 0.50f),
            new Keyframe(1.00f, 0.00f)
        );

        [Tooltip("曝光过曝与暖金大气漫射曲线（在白气转黄->璀璨金黄段抬起，让镜头与背景同步被金光照亮）")]
        public AnimationCurve warmSurgeCurve = new AnimationCurve(
            new Keyframe(0.00f, 0.00f),
            new Keyframe(0.14f, 0.18f),
            new Keyframe(0.48f, 1.00f),
            new Keyframe(0.78f, 0.45f),
            new Keyframe(1.00f, 0.00f)
        );

        [Tooltip("自动把当前爆发父物体的世界坐标投影到屏幕 UV 作为径向爆心（Scene/Game 双视口同步）")]
        public bool followControllerCenter = true;

        [Header("Radial Zoom Blur And RGB Chromatic Split")]
        [Range(0f, 0.16f)] public float radialBlurStrength = 0.048f;
        [Range(0f, 0.04f)] public float chromaticSplit = 0.014f;
        [Range(0f, 0.45f)] public float innerProtectRadius = 0.12f;
        [Range(0.02f, 0.6f)] public float innerProtectSoftness = 0.24f;

        [Header("Dynamic Vignette And Golden Exposure Wash")]
        [Range(0f, 1f)] public float vignetteStrength = 0.72f;
        [Range(0.05f, 0.8f)] public float vignetteStart = 0.26f;
        [Range(0.05f, 1.0f)] public float vignetteSoftness = 0.58f;
        public Color vignetteColor = new Color(0.06f, 0.03f, 0.12f, 1f);
        [Range(0f, 1.5f)] public float exposureBoost = 0.34f;
        [Range(0f, 1.0f)] public float warmWashIntensity = 0.28f;
        [Range(0f, 1.5f)] public float coreGlowBoost = 0.22f;
        public Color warmWashColor = new Color(1.00f, 0.68f, 0.24f, 1f);

        [Header("Micro Shake And Lens Punch")]
        [Range(0f, 0.04f)] public float shakeAmplitude = 0.012f;
        [Range(10f, 120f)] public float shakeFrequency = 52f;
        [Range(1f, 15f)] public float shakeDecay = 6.5f;
        [Range(0f, 0.40f)] public float lensPunchStrength = 0.14f;

        [Header("Fast Radial Tearing (Zero-Atan2 / Zero-Pow)")]
        [Tooltip("径向撕裂噪声贴图；留空自动复用冲击帧贴图或 Feature 默认贴图（全空时自动走极速纯 ALU 回退）")]
        public Texture2D tearScratchTexture;
        [Tooltip("外圈径向撕裂拉扯强度（0=完全跳过零开销）")]
        [Range(0f, 0.25f)] public float radialTearStrength = 0.085f;
        [Tooltip("360° 撕裂射线角向密度（自动取整保证零接缝）")]
        [Range(1f, 12f)] public float tearAngularTiling = 6f;
        [Tooltip("锯齿尖锐度（0=柔和拉扯，1=锋利刀割尖刺；纯乘法零 pow）")]
        [Range(0f, 1f)] public float tearSharpness = 0.75f;
        [Tooltip("撕裂作画抽帧频率（Hz，0=静止）")]
        [Range(0f, 60f)] public float tearFlickerFPS = 18f;

        public void ApplyRadialTearPreset()
        {
            radialTearStrength = 0.085f;
            tearAngularTiling = 6f;
            tearSharpness = 0.75f;
            tearFlickerFPS = 18f;
        }
    }

    [Serializable]
    public sealed class SpaceCollapsePostTrack
    {
        public bool enabled = true;
        public float startTime = 0.12f;
        public float endTime = 1.08f;

        [Tooltip("空间向心坍缩强度曲线（蓄力期由弱渐强，在爆发前夕飙升至最高张力后瞬间切入冲击帧）")]
        public AnimationCurve intensityCurve = new AnimationCurve(
            new Keyframe(0.00f, 0.00f),
            new Keyframe(0.32f, 0.28f),
            new Keyframe(0.72f, 0.78f),
            new Keyframe(0.94f, 1.00f),
            new Keyframe(1.00f, 0.00f)
        );

        [Tooltip("自动把当前爆发父物体的世界坐标投影到屏幕 UV 作为坍缩奇点中心（Scene/Game 双视口同步）")]
        public bool followControllerCenter = true;

        [Header("Localized Center Gravitational Collapse")]
        [Tooltip("中心附近引力拉扯与坍缩强度（只聚焦核心周边，不扭弯外围直线光束）")]
        [Range(0f, 0.25f)] public float pullStrength = 0.068f;
        [Tooltip("中心坍缩扭曲影响半径（默认 0.30 仅收束在中心奇点附近）")]
        [Range(0.08f, 0.85f)] public float collapseRadius = 0.30f;
        [Tooltip("中心局部轻微时空扭转弧度（负顺正逆）")]
        [Range(-0.6f, 0.6f)] public float swirlStrength = -0.09f;

        [Header("Inward Trail, Local Chromatic Instability And Tremor")]
        [Tooltip("中心局部向心引力波纹振幅")]
        [Range(0f, 0.03f)] public float rippleAmplitude = 0.006f;
        [Tooltip("引力波纹疏密频率")]
        [Range(4f, 48f)] public float rippleFrequency = 26f;
        [Tooltip("引力波纹向中心推进速度")]
        [Range(0f, 30f)] public float rippleSpeed = 14f;
        [Tooltip("向心径向拖影拉伸强度（0关闭）")]
        [Range(0f, 0.12f)] public float stretchBlurStrength = 0.032f;
        [Tooltip("中心局部空间色散强度（增强空间不稳定感）")]
        [Range(0f, 0.03f)] public float chromaticSplit = 0.011f;
        [Tooltip("局部色散与空间波纹的高频不稳定脉动幅度")]
        [Range(0f, 1f)] public float instabilityFlicker = 0.48f;
        [Tooltip("蓄力吸入期递增式相机微颤幅度（随能量飙升颤抖越明显）")]
        [Range(0f, 0.025f)] public float shakeAmplitude = 0.0055f;
        [Tooltip("吸入微颤频率 (Hz)")]
        [Range(15f, 120f)] public float shakeFrequency = 68f;
        [Tooltip("蓄力坍缩期的四周气压暗角强度")]
        [Range(0f, 0.9f)] public float vignetteStrength = 0.36f;
        public Color vignetteTint = new Color(0.14f, 0.05f, 0.22f, 1f);

        public void ApplyTightCenterPreset()
        {
            pullStrength = 0.068f;
            collapseRadius = 0.30f;
            swirlStrength = -0.09f;
            rippleAmplitude = 0.006f;
            rippleFrequency = 26f;
            rippleSpeed = 14f;
            stretchBlurStrength = 0.032f;
            chromaticSplit = 0.011f;
            instabilityFlicker = 0.48f;
            shakeAmplitude = 0.0055f;
            shakeFrequency = 68f;
            vignetteStrength = 0.36f;
        }
    }

    [Serializable]
    public sealed class CameraRecoilTrack
    {
        public bool enabled = true;
        public float startTime = 1.18f;
        public float endTime = 1.72f;

        [Tooltip("要震退的相机；留空则自动查找场景 Main Camera（绝不劫持 SceneView 编辑相机）")]
        public Camera targetCamera;

        [Tooltip("编辑模式拖进度条/预览播放时实时预览相机震退（保存场景、切 Play、脚本编译或禁用时 100% 无损归位）")]
        public bool previewInEditMode = true;

        [Tooltip("勾选：沿爆心反方向直线震飞；取消：沿相机自身正后方 (-forward) 震退")]
        public bool pushAwayFromCenter = true;

        [Tooltip("勾选：震退窗口结束后保持退后位置，直到时间轴回到起爆前/循环/禁用时再复位（适合震退后刹停在远处）")]
        public bool holdAtEnd = false;

        [Tooltip("相机后退位移曲线（0=原位，1=达到最大震退距离；默认急速震飞后柔和回弹）")]
        public AnimationCurve recoilCurve = CreateBounceBackCurve();

        [Header("3D Knockback And FOV Kick")]
        [Tooltip("被爆炸冲击波震退的最大后移距离（米）")]
        [Range(0f, 30f)] public float recoilDistance = 6.5f;
        [Tooltip("被震退瞬间伴随的广角张开幅度（度；正值拉大广角增强推背冲击，负值做滑动变焦压迫）")]
        [Range(-15f, 35f)] public float fovKick = 12.0f;
        [Range(45f, 120f)] public float maxFov = 75f;
        [Tooltip("广角冲击后的呼吸回弹比例（0=与机身同向滑行不抵消后退感；有复杂3D前景时可调高出 Dolly-Zoom 呼吸感）")]
        [Range(0f, 1f)] public float fovReturnDecay = 0.0f;
        [Tooltip("起爆瞬间镜头受冲击微微上扬的最大仰角（度；按临界阻尼平滑回正，彻底消除平移滑轨的僵硬感）")]
        [Range(-8f, 8f)] public float pitchKick = 2.6f;

        public float EvaluateFov(float u,float disp)
        {
            float decay = Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(0.08f,1f,u)) * Mathf.Clamp01(fovReturnDecay);
            float start = maxFov - Mathf.Max(0f,fovKick); // 从上限预留冲击幅度，避免叠加场景保存的预览广角
            return Mathf.Clamp(start + fovKick * disp * (1f - decay),10f,maxFov);
        }

        public static AnimationCurve CreateBounceBackCurve()
        {
            return new AnimationCurve(
                new Keyframe(0.00f, 0.00f, 0f, 11.5f),
                new Keyframe(0.08f, 0.72f, 4.2f, 4.2f),
                new Keyframe(0.22f, 1.00f, 0f, 0f),
                new Keyframe(0.56f, 0.74f, -1.1f, -1.1f),
                new Keyframe(1.00f, 0.00f, 0f, 0f)
            );
        }

        public static AnimationCurve CreateHoldBackCurve()
        {
            // 起爆猛炸飞(前18%轰出50%) -> 惯性大滑行(18%~78%持续滑出45.5%) -> 空气阻力慢慢停稳(78%~100%，全程严格减速无顿挫)
            return new AnimationCurve(
                new Keyframe(0.00f, 0.000f, 0f, 4.60f),
                new Keyframe(0.18f, 0.500f, 1.65f, 1.65f),
                new Keyframe(0.48f, 0.810f, 0.72f, 0.72f),
                new Keyframe(0.78f, 0.955f, 0.34f, 0.34f),
                new Keyframe(1.00f, 1.000f, 0f, 0f)
            );
        }

        public void ApplyBounceBackPreset()
        {
            holdAtEnd = false;
            recoilCurve = CreateBounceBackCurve();
            fovReturnDecay = 0.35f;
            pitchKick = 2.2f;
        }

        public void ApplyHoldBackPreset()
        {
            holdAtEnd = true;
            recoilCurve = CreateHoldBackCurve();
            fovReturnDecay = 0.0f;
            pitchKick = 2.6f;
        }
    }

    [Serializable]
    public sealed class MeteorEmergenceTrack
    {
        public bool enabled = true;
        public float startTime = 1.18f;
        public float endTime = 5.20f;

        [Header("Volumetric Cloud Eye Breach")]
        [Tooltip("勾选：爆炸时自动炸开超级风暴涡眼空洞，并将云洞核心切向炽热金橙白光（纯运行时/预览覆盖，绝不改脏渲染管线资产）")]
        public bool linkCloudEyeBreach = true;
        [Tooltip("云洞炸开程度曲线（0=闭合风暴，1=完全破开云洞）")]
        public AnimationCurve eyeOpenCurve = CreateDefaultEyeOpenCurve();
        [Tooltip("破洞时涡眼半径扩张增量（叠加在超级风暴 eyeRadiusRatio 上）")]
        [Range(0f, 0.35f)] public float eyeRadiusBoost = 0.14f;
        [Tooltip("破洞时核心内发光额外增量（叠加在超级风暴 glowIntensity 上）")]
        [Range(0f, 60f)] public float glowIntensityAdd = 26f;
        [Tooltip("云洞炽热金橙色调切换曲线（0=风暴原色，1=炽热金橙白光）")]
        public AnimationCurve glowColorBlendCurve = CreateDefaultGlowColorCurve();
        [ColorUsage(false, true)] public Color breachGlowColor = new Color(3.10f, 1.25f, 0.16f, 1f);
        [ColorUsage(false, true)] public Color breachCoreColor = new Color(4.20f, 2.90f, 1.10f, 1f);

        [Header("Meteor Rig And Cloud-Breach Plunge")]
        [Tooltip("陨石总节点（如 YHSmoke，含烟雾拖尾、MeteorBowShock 激波罩、碎片与陨石岩体）；留空点击自动绑定可自动查找 YHSmoke")]
        public Transform meteorRoot;
        [Tooltip("可选：陨石岩石子物体（用于冲锋时自转翻滚；留空时自动查找子物体中的 MeteorRock / 陨石）")]
        public Transform rockVisual;
        [Tooltip("编辑模式拖进度条/预览播放时实时预览破云开洞与陨石冲锋（保存/切 Play/编译/禁用时 100% 无损归位）")]
        public bool previewInEditMode = true;
        [Tooltip("窗口外及现身时刻之前自动隐藏陨石总节点")]
        public bool hideBeforeEmergence = true;
        [Tooltip("陨石在窗口内正式破云现身的归一化时刻（0=与爆炸同步，0.14=爆炸后约0.55秒从云洞中央钻出）")]
        [Range(0f, 0.75f)] public float meteorAppearNormalized = 0.14f;
        [Tooltip("勾选：沿当前主相机仰视视线从云洞正中朝镜头俯冲而来；取消：从控制器正上方沿竖直轴下坠")]
        public bool followMainCameraAxis = true;
        [Tooltip("陨石破云起点距相机距离（米，建议 120~150 以兼顾云洞纵深与激波罩剔除距离）")]
        [Range(20f, 240f)] public float spawnDistance = 140f;
        [Tooltip("陨石俯冲终点距相机距离（米，越近压迫感越强）")]
        [Range(3f, 80f)] public float endDistance = 16f;
        [Tooltip("屏幕横纵偏移（米，X=左右，Y=上下，用于微调陨石钻出云洞时的构图位置）")]
        public Vector2 lateralOffset = Vector2.zero;
        [Tooltip("陨石俯冲位移曲线（0=云洞深处起点，1=逼近镜头终点；默认先缓出云洞再极速扑面）")]
        public AnimationCurve diveProgressCurve = CreateDefaultDiveCurve();
        [Tooltip("陨石整体缩放曲线（从云洞核心亮斑钻出并迅速放大成遮天巨岩）")]
        public AnimationCurve scaleCurve = CreateDefaultScaleCurve();
        [Tooltip("自动将陨石局部 -Z 迎风鼻尖对齐俯冲方向，+Z 烟雾拖尾朝向云洞深处")]
        public bool alignMeteorForward = true;
        [Tooltip("陨石岩体翻滚角速度（度/秒，仅作用于 rockVisual 子物体，不影响激波罩与拖尾朝向）")]
        public Vector3 rockSpinSpeed = new Vector3(18f, 34f, -12f);
        [Tooltip("编辑模式拖动进度条时同步模拟陨石烟雾与碎片粒子")]
        public bool simulateParticlesInEditMode = true;
        [Tooltip("运行时隐藏左上角「烟雾下落」调试 UI（取消勾选立即显示，运行中也可按 H 键切换）")]
        public bool hideSmokeFallUI = true;

        public static AnimationCurve CreateDefaultEyeOpenCurve()
        {
            return new AnimationCurve(
                new Keyframe(0.00f, 0.00f, 0f, 16f),
                new Keyframe(0.06f, 0.86f, 4.5f, 2.2f),
                new Keyframe(0.16f, 1.00f, 0f, 0f),
                new Keyframe(0.82f, 1.00f, 0f, -0.4f),
                new Keyframe(1.00f, 0.72f, -1.6f, 0f)
            );
        }

        public static AnimationCurve CreateDefaultGlowColorCurve()
        {
            return new AnimationCurve(
                new Keyframe(0.00f, 0.00f, 0f, 18f),
                new Keyframe(0.06f, 1.00f, 0f, 0f),
                new Keyframe(0.82f, 1.00f, 0f, 0f),
                new Keyframe(1.00f, 0.75f, -1.4f, 0f)
            );
        }

        public static AnimationCurve CreateDefaultDiveCurve()
        {
            return new AnimationCurve(
                new Keyframe(0.00f, 0.00f, 0f, 0.25f),
                new Keyframe(0.28f, 0.14f, 0.75f, 0.75f),
                new Keyframe(0.65f, 0.56f, 1.55f, 1.55f),
                new Keyframe(1.00f, 1.00f, 1.10f, 0f)
            );
        }

        public static AnimationCurve CreateDefaultScaleCurve()
        {
            return new AnimationCurve(
                new Keyframe(0.00f, 0.08f, 0f, 3.2f),
                new Keyframe(0.18f, 0.58f, 1.8f, 1.8f),
                new Keyframe(0.48f, 0.94f, 0.65f, 0.65f),
                new Keyframe(1.00f, 1.22f, 0.35f, 0f)
            );
        }

        public void ApplyStarRailBreachPreset(float cutTime)
        {
            float baseStart = cutTime > 0.05f ? cutTime : 1.18f;
            enabled = true;
            startTime = baseStart;
            endTime = Mathf.Max(baseStart + 4.02f, 5.20f);
            linkCloudEyeBreach = true;
            eyeOpenCurve = CreateDefaultEyeOpenCurve();
            eyeRadiusBoost = 0.14f;
            glowIntensityAdd = 26f;
            glowColorBlendCurve = CreateDefaultGlowColorCurve();
            breachGlowColor = new Color(3.10f, 1.25f, 0.16f, 1f);
            breachCoreColor = new Color(4.20f, 2.90f, 1.10f, 1f);
            hideBeforeEmergence = true;
            meteorAppearNormalized = 0.14f;
            followMainCameraAxis = true;
            spawnDistance = 140f;
            endDistance = 16f;
            lateralOffset = Vector2.zero;
            diveProgressCurve = CreateDefaultDiveCurve();
            scaleCurve = CreateDefaultScaleCurve();
            alignMeteorForward = true;
            rockSpinSpeed = new Vector3(18f, 34f, -12f);
        }
    }

    [Serializable]
    public sealed class YHSmokeTrack
    {
        public bool enabled = true;
        public float startTime = 1.55f;
        public float endTime = 4.87f;

        [Header("Target Rig")]
        [Tooltip("YHSmoke 总节点（含烟雾粒子、MeteorBowShock 激波罩、碎片与 MeteorRock 岩体）；留空自动绑定场景中的 YHSmoke")]
        public Transform targetRoot;
        [Tooltip("可选：陨石岩石子物体（用于冲锋时自转翻滚；留空自动查找子物体中的 MeteorRock / 陨石）")]
        public Transform rockVisual;

        [Header("Timeline Preview & Visibility")]
        [Tooltip("编辑模式拖进度条/预览播放时实时预览 YHSmoke 显现、俯冲与烟雾粒子（保存/切 Play/编译/禁用时 100% 无损归位）")]
        public bool previewInEditMode = true;
        [Tooltip("轨道区间外自动隐藏 YHSmoke（进入 startTime 时才激活并播放）")]
        public bool hideOutsideWindow = true;
        [Tooltip("编辑模式拖动进度条时同步模拟 YHSmoke 烟雾与碎片粒子")]
        public bool simulateParticlesInEditMode = true;
        [Tooltip("运行时隐藏左上角「烟雾下落」调试 UI（取消勾选立即显示，运行中也可按 H 键切换）")]
        public bool hideSmokeFallUI = true;

        [Header("Screen Position & Size")]
        [Tooltip("勾选：按相机屏幕视口比例 (0~1) 确定起点与终点，并沿两点的严格 3D 直线下坠（绝不拐弯）；取消：沿相机正中轴线或垂直轴俯冲")]
        public bool useScreenViewportAnchor = true;
        [Tooltip("陨石入场的屏幕位置（X: 0左~1右，Y: 0下~1上；默认 0.49, 0.92 对应顶部正中）")]
        public Vector2 startViewport = new Vector2(0.49f, 0.92f);
        [Tooltip("俯冲结束时相对起点的屏幕位置偏移（默认 0.01, -0.57 → 终点 0.50, 0.35 覆盖中下方视野）")]
        public Vector2 endViewportDelta = new Vector2(0.01f, -0.57f);
        [Tooltip("陨石整体大小倍率（直接缩放 YHSmoke 烟雾、激波罩、碎片与岩体，俯冲与原地模式均生效）")]
        [Range(0.05f, 12f)] public float overallScale = 3.8f;
        public const float DefaultTemplateScale = 2.8954043f;
        [Min(0.01f)] public float templateScale = DefaultTemplateScale;

        [Header("Plunge Trajectory")]
        [Tooltip("勾选：驱动 YHSmoke 沿严格 3D 直线俯冲；取消：保留 YHSmoke 场景原位，仅按时间轴控制显隐、大小与粒子播放")]
        public bool drivePlungeTrajectory = true;
        [Tooltip("勾选：沿当前主相机仰视视线朝镜头俯冲而来；取消：从控制器正上方沿竖直轴下坠")]
        public bool followMainCameraAxis = true;
        [Tooltip("入场起点距相机距离（米，默认 85 让 1.55s 刚出现即为清晰明亮火球）")]
        [Range(20f, 240f)] public float spawnDistance = 85f;
        [Tooltip("俯冲终点距相机距离（米，默认 18 覆盖约 80% 视野且安全远离近裁面不穿切）")]
        [Range(5f, 80f)] public float endDistance = 18f;
        [Tooltip("额外世界米级横纵微调偏移（X=左右，Y=上下）")]
        public Vector2 lateralOffset = Vector2.zero;
        [Tooltip("沿 3D 直线的推进进度曲线（0=起点，1=终点；仅调快慢节奏，绝不改变直线路径）")]
        public AnimationCurve diveProgressCurve = CreateDefaultDiveCurve();
        [Tooltip("随时间变化的缩放曲线（会与上方「整体大小倍率」相乘；默认平缓微涨，主要靠真实 3D 透视自然放大）")]
        public AnimationCurve scaleCurve = CreateDefaultScaleCurve();
        [Tooltip("自动将局部 -Z 迎风鼻尖对齐俯冲直线方向，+Z 烟雾拖尾共线朝向后方高空")]
        public bool alignMeteorForward = true;
        [Tooltip("陨石岩体翻滚角速度（度/秒，仅作用于 rockVisual 子物体，不影响激波罩与拖尾朝向）")]
        public Vector3 rockSpinSpeed = new Vector3(18f, 34f, -12f);

        public static AnimationCurve CreateDefaultDiveCurve()
        {
            return new AnimationCurve(
                new Keyframe(0.00f, 0.00f, 0f, 0.85f),
                new Keyframe(0.50f, 0.54f, 1.12f, 1.12f),
                new Keyframe(0.82f, 0.86f, 0.92f, 0.92f),
                new Keyframe(1.00f, 1.00f, 0.65f, 0f)
            );
        }

        public static AnimationCurve CreateDefaultScaleCurve()
        {
            return new AnimationCurve(
                new Keyframe(0.00f, 0.90f, 0f, 0.25f),
                new Keyframe(0.50f, 1.03f, 0.25f, 0.25f),
                new Keyframe(1.00f, 1.15f, 0.20f, 0f)
            );
        }

        public void ResetToDefault(float defaultStart = 1.55f, float defaultEnd = 4.87f)
        {
            enabled = true;
            startTime = defaultStart;
            endTime = Mathf.Max(defaultStart + 0.05f, defaultEnd);
            previewInEditMode = true;
            hideOutsideWindow = true;
            simulateParticlesInEditMode = true;
            hideSmokeFallUI = true;
            useScreenViewportAnchor = true;
            startViewport = new Vector2(0.49f, 0.92f);
            endViewportDelta = new Vector2(0.01f, -0.57f);
            overallScale = 3.8f;
            templateScale = DefaultTemplateScale;
            drivePlungeTrajectory = true;
            followMainCameraAxis = true;
            spawnDistance = 85f;
            endDistance = 18f;
            lateralOffset = Vector2.zero;
            diveProgressCurve = CreateDefaultDiveCurve();
            scaleCurve = CreateDefaultScaleCurve();
            alignMeteorForward = true;
            rockSpinSpeed = new Vector3(18f, 34f, -12f);
        }
    }

    [Serializable]
    public struct RainLayer
    {
        public int count;
        public Vector2 depth;
        public float top, bottom, scale, radius;
        public float stretch;

        public RainLayer(int count,Vector2 depth,float top,float bottom,float scale,float radius,float stretch)
        {
            this.count = count;
            this.depth = depth;
            this.top = top;
            this.bottom = bottom;
            this.scale = scale;
            this.radius = radius;
            this.stretch = stretch;
        }
    }

    [Serializable]
    public struct Stage2RainSettings
    {
        public RainLayer near, mid, far;
        public int seed;
        public float halfWidth, maxTilt, foregroundScale, heightJitter;
        public Vector2 lead, initialSpeed, sizeRange;
        public float brightness, smokeWidth, smokeLifetime;
        public float scatter, fireDuration;
        public Vector2 nearXZJitter;
        public bool hasNearXZJitter;
        public bool simpleMidRain, midSmoke;
        public float midSmokeWidth;
        public float farTintBrightness, rainWidthScale;
        public int closeCount;
        public float closeRatio;
        public bool fragments;
        public float fragmentLife, fragmentSpeed, fragmentNoise, fragmentTrail;
        public int Total => near.count + mid.count + far.count;

        public static Stage2RainSettings Default => new Stage2RainSettings
        {
            near = new RainLayer(9,new Vector2(150f,220f),0.70f,0.39f,0.72f,2.8f,1f),
            mid = new RainLayer(18,new Vector2(250f,400f),0.67f,0.42f,0.63f,1.65f,2.2f),
            far = new RainLayer(56,new Vector2(450f,700f),1.1f,0.46f,0.54f,1.1f,6.5f),
            midSmoke = true, midSmokeWidth = 0.38f, closeCount = 3, closeRatio = 0.65f,
            farTintBrightness = 1f, rainWidthScale = 1f,
            nearXZJitter = new Vector2(0.18f,0.27f), hasNearXZJitter = true,
            seed = 42, halfWidth = 0.588f, maxTilt = 28f, foregroundScale = 0.2f, heightJitter = 1f,
            lead = new Vector2(0.38f,0.62f), initialSpeed = new Vector2(0.78f,0.98f), sizeRange = new Vector2(0.82f,1.18f),
            brightness = 1f, smokeWidth = 0.46f, smokeLifetime = 1.35f, scatter = 0.8f, fireDuration = 1.55f,
            fragments = true, fragmentLife = 0.65f, fragmentSpeed = 1f, fragmentNoise = 1f, fragmentTrail = 0.35f
        };
    }

    [Serializable]
    public struct ImpactWaveStyle
    {
        public Color waveStart, waveMiddle, waveEnd, waveCore;
        public Color waveSpot, waveRimStart, waveRimEnd;
        public float brightness, rimBrightness, coolStart, coolEnd;
        public static ImpactWaveStyle Default => new ImpactWaveStyle
        {
            brightness = 1f, rimBrightness = 1f, coolStart = 0.08f, coolEnd = 0.50f,
            waveStart = new Color(7.2f,5.4f,0.02f),
            waveMiddle = new Color(7.6f,2.6f,0.01f),
            waveEnd = new Color(5.8f,0.92f,0.005f),
            waveCore = new Color(13.5f,11.2f,1.8f),
            waveSpot = new Color(3.4f,0.38f,0.005f),
            waveRimStart = new Color(8.5f,6.2f,0.05f),
            waveRimEnd = new Color(4.2f,0.85f,0.01f),
        };
    }

    [Serializable]
    public struct ImpactBurstStyle
    {
        public ImpactWaveStyle wave;
        public float domeHeight, domeOpacity, shellRadius, shellBrightness;
        public float warp, streak, scroll, dissolve;
        public float ringRadius, ringWidth, ringBrightness, ringWarp;
        public float craterRadius, craterDuration, craterDarkness, craterGlow;
        public float ridgeScale, ridgeRadius, ridgeTilt, ridgeGlow;
        public float ridgeHeight, ridgeSpread, groundCrackWidth, groundLavaGlow;
        public float flashTime, flashStrength, flare, spark;
        public Vector4 violetShape; // 起始半径、径向拉伸、横向宽度、纵向高度
        public Vector3 violetTiming; // 扩张结束、淡出开始、淡出结束（爆炸进度）
        public static ImpactBurstStyle Default => new ImpactBurstStyle
        {
            wave = ImpactWaveStyle.Default,
            domeHeight = 0.82f, domeOpacity = 0.90f, shellRadius = 1.28f, shellBrightness = 1f,
            warp = 1f, streak = 1f, scroll = 1f, dissolve = 0.32f,
            craterRadius = 1.55f, craterDuration = 2.8f, craterDarkness = 0.58f, craterGlow = 1.35f,
            ridgeScale = 1f, ridgeRadius = 0.85f, ridgeTilt = 1f, ridgeGlow = 1.2f, ridgeHeight = 1f, ridgeSpread = 3f,
            groundCrackWidth = 1f, groundLavaGlow = 1.2f,
            ringRadius = 2.2f, ringWidth = 0.32f, ringBrightness = 1f, ringWarp = 1f,
            flashTime = 0.1f, flashStrength = 1f, flare = 1f, spark = 1f,
            violetShape = new Vector4(1.1f,0.7f,1.12f,1.25f), violetTiming = new Vector3(0.45f,0.42f,0.76f)
        };
    }

    [Serializable]
    public struct CloseFaceSettings
    {
        public float forwardOffset, sideOffset, radiusScale;
        public float glow, triggerRatio, fadeStart;
        public static CloseFaceSettings Default => new CloseFaceSettings { radiusScale = 1f, glow = 1f, triggerRatio = 0.55f, fadeStart = 0.28f };
    }

    [Serializable]
    public struct Stage2ImpactSettings
    {
        public bool enabled;
        public int nearCount, midCount;
        public float startOffset;
        [UnityEngine.Serialization.FormerlySerializedAs("impactSpawnDuration")]
        [UnityEngine.Serialization.FormerlySerializedAs("totalWindowDuration")]
        public float spawnDuration, midImpactLead;
        public Vector2 fallDurationRange;
        public float nearDistanceRatio, trailFadeHold;
        public float trailLifeRatio, trailFireScale, trailWidthScale;
        public Vector2 midDistanceRange;
        public float midFarScale;
        public bool burstEnabled, burstFireEnabled;
        public float burstViolet, burstFireScale;
        public int burstFireCount;
        public ImpactBurstStyle burstStyle;
        public float burstRadius, burstDuration, burstBrightness, burstDebris;
        public CloseFaceSettings penultimateFace, lastFace;
        public int closeFaceBurstCount;
        public float closeFaceDistance, closeFaceRadiusScale;
        public static Stage2ImpactSettings Default => new Stage2ImpactSettings
        {
            enabled = true, nearCount = 8, midCount = 17, spawnDuration = 0f,
            midDistanceRange = new Vector2(52f,220f), midFarScale = 2.2f,
            fallDurationRange = new Vector2(0.2f,0.4f), nearDistanceRatio = 0.65f, trailFadeHold = 1.5f,
            trailLifeRatio = 0.85f, trailFireScale = 3f, trailWidthScale = 0.55f,
            burstStyle = ImpactBurstStyle.Default,
            penultimateFace = CloseFaceSettings.Default, lastFace = CloseFaceSettings.Default,
            closeFaceBurstCount = 2, closeFaceDistance = 7.5f, closeFaceRadiusScale = 1.85f,
            burstViolet = 1f, burstFireEnabled = true, burstFireScale = 1f, burstFireCount = 7,
            burstEnabled = true, burstRadius = 10f, burstDuration = 0.68f, burstBrightness = 1f, burstDebris = 1f
        };
    }

    [Serializable]
    public sealed class Stage2RainTrack
    {
        public Transform impactGround;
        public Texture2D impactBurstNoise, impactBurstShapes, impactBurstDomeFire;
#if UNITY_EDITOR
        public void EnsureImpactBurstNoise()
        {
            const string alpha = "Assets/0YZLibrary/Textures/Alpha/";
            if (impactBurstShapes == null || impactBurstShapes.name == "T_Impact_Shapes_RGB_512" || impactBurstShapes.name == "T_Impact_Shapes_RGB_512 (1)")
                impactBurstShapes = AssetDatabase.LoadAssetAtPath<Texture2D>(alpha + "T_Impact_Shapes_RGBA_512.png");
            if (impactBurstDomeFire == null) impactBurstDomeFire = AssetDatabase.LoadAssetAtPath<Texture2D>(alpha + "T_Impact_DomeFire_512.png");
            if (impactBurstNoise == null) impactBurstNoise = AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/0YZLibrary/Textures/Noise/StormNoise_RGB_256.png");
        }
#endif
        public Stage2ImpactSettings impact = Stage2ImpactSettings.Default;
        public float impactStartTime, impactEndTime;
        public bool impactPreview, impactSimulate;
        [HideInInspector] public bool impactTrackInitialized;
        public int ImpactCount => Mathf.Clamp(impact.nearCount,0,settings.near.count) + Mathf.Clamp(impact.midCount,0,settings.mid.count);
        [HideInInspector] public bool impactDefaultsV2Applied;
        [HideInInspector] public bool burstRadiusMigrated;
        public int Total => settings.Total;
        public bool enabled, previewInEditMode = true, simulateParticlesInEditMode = true;
        public bool customTiming;
        public float startTime, endTime;
        public Transform templateOverride, rainSmokeSource;
        public float masterBrightness = 1f;
        public Stage2RainSettings settings;
    }

    [Serializable]
    public sealed class MeteorSwarmTrack
    {
        public bool enabled = true;
        public float startTime = 1.55f;
        public float endTime = 2.80f;

        [Header("模板与预览")]
        [Tooltip("留空自动复用场景中的 YHSmoke 作为实例化模板（0 新美术资源，所有实例共享统一距离 LOD）")]
        public Transform templateOverride;
        [Tooltip("编辑模式拖进度条/预览播放时实时实例化预览（对象池带 HideAndDontSave，保存/编译/停播自动销毁，绝不污染场景）")]
        public bool previewInEditMode = true;
        [Tooltip("编辑模式拖动进度条时同步模拟每颗流星的烟雾与碎片粒子")]
        public bool simulateParticlesInEditMode = true;

        [Header("群落规模与错峰节奏")]
        [Range(1, 24)] public int meteorCount = 12;
        // 兼容旧场景。首次读取时把第二镜配置复制到独立轨道。
        [HideInInspector] public bool rainAfterCut;
        [HideInInspector] public int rainCountPerLayer = 10; // 兼容旧场景密度
        [SerializeField, HideInInspector] private Stage2RainSettings rainSettings;
        public Stage2RainSettings Rain
        {
            get
            {
                if (rainSettings.foregroundScale > 0f)
                {
                    var saved = rainSettings;
                    if (saved.fireDuration <= 0f)
                    {
                        saved.scatter = Stage2RainSettings.Default.scatter;
                        saved.fireDuration = Stage2RainSettings.Default.fireDuration;
                    }
                    if (!saved.hasNearXZJitter)
                    {
                        saved.nearXZJitter = Stage2RainSettings.Default.nearXZJitter;
                        saved.hasNearXZJitter = true;
                    }
                    if (saved.closeRatio <= 0f)
                    {
                        saved.closeCount = Stage2RainSettings.Default.closeCount;
                        saved.closeRatio = Stage2RainSettings.Default.closeRatio;
                    }
                    return saved;
                }
                Stage2RainSettings defaults = Stage2RainSettings.Default;
                defaults.near.count = Mathf.RoundToInt(Mathf.Clamp(rainCountPerLayer,1,12) * 0.9f);
                defaults.mid.count = defaults.near.count * 2;
                defaults.far.count = defaults.near.count * 4;
                return defaults;
            }
            set => rainSettings = value;
        }
        [HideInInspector] public Transform rainGround, rainSmokeSource;
        public int randomSeed = 42;
        [Tooltip("错峰入场比例（0=同时出现，0.28=在前 28% 时间窗内依次错开露头）")]
        [Range(0f, 0.75f)] public float staggerSpread = 0.28f;
        [Tooltip("群落整体大小倍率")]
        [Range(0.1f, 6f)] public float overallScale = 1.0f;
        [Tooltip("单颗随机大小倍率区间（X=最小倍率，Y=最大倍率）")]
        public Vector2 scaleRange = new Vector2(0.55f, 1.15f);

        [Header("3D 直线环形流星雨轨迹（绝不拐弯）")]
        [Tooltip("入场环形屏幕半径区间（围绕画面中心分布，自动避让顶部主角 YHSmoke）")]
        public Vector2 startRingRadius = new Vector2(0.24f, 0.44f);
        [Tooltip("终点径向外扩倍率（>1 沿 3D 直线朝镜头外侧掠过，拉出参考图放射火球尾迹）")]
        [Range(0.8f, 3.0f)] public float outwardSpread = 1.65f;
        [Tooltip("终点额外垂直下沉偏移（负值带出重力下坠感）")]
        [Range(-0.6f, 0.6f)] public float verticalDrop = -0.10f;
        [Tooltip("顶部中央避让半角（度，留出顶中构图空间给主角 YHSmoke）")]
        [Range(0f, 90f)] public float topNotchDegrees = 24f;
        [Tooltip("入场起点深度距离区间（米，远处自动走 LOD1/2，冲近自动切回 LOD0）")]
        public Vector2 spawnDistanceRange = new Vector2(115f, 195f);
        [Tooltip("冲刺终点深度距离区间（米）")]
        public Vector2 endDistanceRange = new Vector2(28f, 95f);
        [Tooltip("沿 3D 直线的推进进度曲线")]
        public AnimationCurve diveProgressCurve = CreateDefaultDiveCurve();
        [Tooltip("自动将激波罩鼻尖 (-Z) 对齐运动直线，烟雾尾焰 (+Z) 共线指向云洞深处")]
        public bool alignMeteorForward = true;
        public Vector3 rockSpinSpeed = new Vector3(24f, 42f, -18f);

        public static AnimationCurve CreateDefaultDiveCurve()
        {
            return new AnimationCurve(
                new Keyframe(0.00f, 0.00f, 0f, 0.80f),
                new Keyframe(0.45f, 0.48f, 1.12f, 1.12f),
                new Keyframe(1.00f, 1.00f, 0.90f, 0f)
            );
        }

        public void ResetToDefault(float defaultStart = 1.55f, float defaultEnd = 2.80f)
        {
            enabled = true;
            startTime = defaultStart;
            endTime = Mathf.Max(defaultStart + 0.05f, defaultEnd);
            previewInEditMode = true;
            simulateParticlesInEditMode = true;
            meteorCount = 12;
            randomSeed = 42;
            staggerSpread = 0.28f;
            overallScale = 1.0f;
            scaleRange = new Vector2(0.55f, 1.15f);
            startRingRadius = new Vector2(0.24f, 0.44f);
            outwardSpread = 1.65f;
            verticalDrop = -0.10f;
            topNotchDegrees = 24f;
            spawnDistanceRange = new Vector2(115f, 195f);
            endDistanceRange = new Vector2(28f, 95f);
            diveProgressCurve = CreateDefaultDiveCurve();
            alignMeteorForward = true;
            rockSpinSpeed = new Vector3(24f, 42f, -18f);
        }
    }

    public struct SwarmLodStats
    {
        public int totalActive;
        public int lod0Count;
        public int lod1Count;
        public int lod2Count;
        public int culledCount;
    }

    [Serializable]
    public struct Stage3BgRainLayer
    {
        public bool enabled;
        [Range(0, 64)] public int count;
        public Vector2 depthMulRange;
        [Range(0.05f, 4f)] public float brightness;
        [Range(0f, 1f)] public float opacity;
        public Color tint;
        [Range(0.05f, 2f)] public float widthScale;
        [Range(0.2f, 6f)] public float lengthScale;
        [Range(0.05f, 3f)] public float fallSpeed;
        [Range(0.25f, 1f)] public float halfWidth;
        [Range(0f, 18f)] public float maxTiltDeg;
        [Range(0f, 1f)] public float scatter;
        [Range(0f, 0.8f)] public float sizeVariation;

        public static Stage3BgRainLayer DefaultMid => new Stage3BgRainLayer
        {
            enabled = true, count = 14, depthMulRange = new Vector2(1.12f, 1.48f),
            brightness = 1.45f, opacity = 0.90f, tint = new Color(1f, 0.88f, 0.62f, 1f),
            widthScale = 0.42f, lengthScale = 1.85f, fallSpeed = 0.85f,
            halfWidth = 0.60f, maxTiltDeg = 4f, scatter = 0.68f, sizeVariation = 0.45f
        };

        public static Stage3BgRainLayer DefaultFar => new Stage3BgRainLayer
        {
            enabled = true, count = 28, depthMulRange = new Vector2(1.60f, 2.25f),
            brightness = 0.85f, opacity = 0.55f, tint = new Color(0.90f, 0.64f, 0.42f, 1f),
            widthScale = 0.22f, lengthScale = 1.45f, fallSpeed = 0.55f,
            halfWidth = 0.68f, maxTiltDeg = 6f, scatter = 0.72f, sizeVariation = 0.50f
        };
    }

    [Serializable]
    public sealed class Stage4SmokeWaveLayer
    {
        public bool enabled = true;
        [Range(0f, 1f)] public float followCamera = 1f;
        public Vector3 originOffset;
        [Range(0f, 80f)] public float centerGap;
        [Range(2f, 140f)] public float wingWidth;
        [Range(0f, 120f)] public float sweepForward;
        [Range(0.1f, 45f)] public float innerHeight;
        [Range(0.5f, 50f)] public float outerHeight;
        [Range(-20f, 20f)] public float baseLift;
        [Range(0.35f, 6f)] public float upCurvePower;
        [Range(-25f, 25f)] public float curlBack;
        [Range(0f, 20f)] public float backLayerDepth;
        [Range(0f, 1.5f)] public float crestSwell = 0.55f;
        [Range(0.1f, 3f)] public float speedScale;
        public float timeOffset;
        [Range(0.3f, 4f)] public float styleTileU;
        [Range(0.3f, 5f)] public float noiseTileU;
        [Range(0f, 1f)] public float styleBalance = 0.82f;
        [Range(0f, 1.5f)] public float distortStrength = 1.15f;
        [Range(0f, 1.2f)] public float erosionStrength = 0.52f;
        [Range(0f, 1f)] public float regionMaskStrength = 0.34f;
        [Range(0f, 1.5f)] public float detailStrength = 0.72f;
        [Range(0.05f, 0.75f)] public float cutThreshold = 0.28f;
        [Range(0.015f, 0.4f)] public float edgeSoftness = 0.28f;
        [Range(0f, 1.5f)] public float dustFringeStrength = 0.75f;
        [Range(0f, 2f)] public float bottomEdgeNoise = 0.95f;
        [Range(0.1f, 1f)] public float tailFadeStart;
        [Range(0.05f, 0.8f)] public float tailFadeSoftness = 0.30f;
        [Range(0f, 1.5f)] public float tailFadeNoiseAmp = 0.58f;
        [Range(0f, 1.5f)] public float tailFadeErode = 0.68f;
        public Texture2D styleTextureOverride, controlTextureOverride;
        public Color coreColor = new Color(0.76f, 0.70f, 0.63f, 1f);
        public Color midColor = new Color(0.45f, 0.41f, 0.39f, 1f);
        public Color shadowColor = new Color(0.19f, 0.18f, 0.19f, 1f);
        public Color groundEdgeColor = new Color(0.11f, 0.10f, 0.10f, 1f);
        public Color backDustColor = new Color(0.48f, 0.44f, 0.42f, 1f);
        [Range(0f, 1f)] public float backDustOpacity = 0.62f;
        [Range(0f, 1f)] public float opacity;
        [ColorUsage(false, true)] public Color sunLightColor = new Color(1.08f, 0.82f, 0.54f, 1f);
        [Range(0f, 4f)] public float sunLightIntensity = 0.78f;
        [Range(0f, 4f)] public float sunRimStrength = 0.62f;
        [Range(0.1f, 1.5f)] public float sunWrap = 0.88f;
        [Range(0.1f, 1.5f)] public float bottomLightScale = 0.45f;
        [Range(0.5f, 3f)] public float topLightScale = 1.15f;
        [Range(0f, 0.75f)] public float lightStartV = 0.22f;
        [Range(0.4f, 4f)] public float lightPower = 1.45f;
        [Range(0.5f, 4f)] public float maxBrightness = 1.32f;
        [Range(0f, 15f)] public float softDepthFade = 3.2f;
        [Range(0f, 1.5f)] public float contactGlow = 0.08f;
        public bool linkMeteorHeight = true;
        [Range(0f, 2f)] public float meteorHighLight = 0.75f, meteorLowLight = 1.22f;

        public float WaveTime(float time) => time * speedScale + timeOffset;

        public void ApplyPreset(bool edgeLayer)
        {
            enabled = true;
            followCamera = 1f;
            originOffset = edgeLayer ? new Vector3(0f, -4f, 34f) : new Vector3(0f, -4.2f, 58f);
            tailFadeNoiseAmp = 0.55f;
            centerGap = edgeLayer ? 24f : 36f;
            wingWidth = edgeLayer ? 56f : 78f;
            sweepForward = edgeLayer ? 26f : 36f;
            innerHeight = edgeLayer ? 2.2f : 1.8f;
            outerHeight = edgeLayer ? 12.8f : 15.5f;
            baseLift = edgeLayer ? -1.5f : -1.8f;
            upCurvePower = edgeLayer ? 1.9f : 2.6f;
            curlBack = edgeLayer ? 2.8f : 2.2f;
            backLayerDepth = edgeLayer ? 2.8f : 3.2f;
            speedScale = edgeLayer ? 0.72f : 0.84f;
            timeOffset = edgeLayer ? 3.41f : 1.73f;
            styleTileU = edgeLayer ? 0.76f : 0.88f;
            noiseTileU = edgeLayer ? 1.12f : 1.25f;
            tailFadeStart = edgeLayer ? 0.82f : 0.72f;
            tailFadeSoftness = edgeLayer ? 0.22f : 0.28f;
            tailFadeErode = edgeLayer ? 0.62f : 0.65f;
            opacity = edgeLayer ? 0.86f : 0.78f;
            sunLightIntensity = edgeLayer ? 0.68f : 0.82f;
            sunRimStrength = edgeLayer ? 0.52f : 0.65f;
            maxBrightness = edgeLayer ? 1.24f : 1.32f;
            softDepthFade = edgeLayer ? 3f : 3.2f;
            coreColor = edgeLayer ? new Color(0.68f, 0.63f, 0.58f) : new Color(0.76f, 0.70f, 0.63f);
            midColor = edgeLayer ? new Color(0.38f, 0.35f, 0.34f) : new Color(0.45f, 0.41f, 0.39f);
            shadowColor = edgeLayer ? new Color(0.15f, 0.14f, 0.15f) : new Color(0.19f, 0.18f, 0.19f);
        }
    }

    [Serializable]
    public sealed class Stage4WindParticlesLayer
    {
        [Range(0.1f, 4f)] public float densityMultiplier = 1f;
        [Range(0f, 1.5f)] public float rockSizeRandom = 0.65f;
        [Range(0f, 1.5f)] public float starSizeRandom = 0.50f;
        [Range(0f, 1.2f)] public float speedRandom = 0.37f;
        public bool enabled, continuousFlow, alignToStage4Wind, useStage3Colors;
        public float followCamera, pitchDeg;
        public Vector3 originOffset;
        public int particleCount, particleSeed;
        public float visibleRatio, rockRatio;
        public Vector2 startDepth, startRadius;
        public float endZ, outerSpreadX, outerSpreadY, arcAngleDeg;
        public float rockSpeed, starSpeed, accelPower, turbulenceAmp;
        public float rockSize, rockSpin, rockRimStrength, rockOpacity;
        public float starSize, starCrossRatio, starDiamondRatio, starTwinkle;
        public float sparkStretch, starBrightness, softDepth, nearFade;
        public Color rockShadowColor, rockLitColor;
        [ColorUsage(false, true)] public Color rockRimColor, starCoreColor, starOuterColor, sparkColor;

        public Stage4WindParticlesLayer() => ApplyDefaults();

        public void ResetVariations()
        {
            densityMultiplier = 1f;
            rockSizeRandom = 0.65f;
            starSizeRandom = 0.50f;
            speedRandom = 0.37f;
        }

        public void ApplyDefaults()
        {
            ResetVariations();
            enabled = true;
            continuousFlow = true;
            followCamera = 1f;
            alignToStage4Wind = true;
            pitchDeg = -10f;
            originOffset = new Vector3(0f, 3f, 0f);
            particleCount = 420;
            particleSeed = 4096;
            visibleRatio = 1f;
            rockRatio = 0.34f;
            startDepth = new Vector2(90f, 155f);
            endZ = -6f;
            startRadius = new Vector2(5f, 22f);
            outerSpreadX = 62f;
            outerSpreadY = 38f;
            arcAngleDeg = 260f;
            rockSpeed = 0.58f;
            starSpeed = 0.72f;
            accelPower = 1.65f;
            turbulenceAmp = 2.4f;
            rockSize = 0.28f;
            rockSpin = 5.5f;
            rockRimStrength = 1.35f;
            rockOpacity = 0.92f;
            starSize = 0.30f;
            starCrossRatio = 0.20f;
            starDiamondRatio = 0.22f;
            starTwinkle = 0.35f;
            sparkStretch = 4.6f;
            starBrightness = 1.65f;
            softDepth = 1.2f;
            nearFade = 5.5f;
            useStage3Colors = true;
            rockShadowColor = new Color(0.13f, 0.085f, 0.065f, 1f);
            rockLitColor = new Color(0.36f, 0.23f, 0.14f, 1f);
            rockRimColor = new Color(1.45f, 0.78f, 0.28f, 1f);
            starCoreColor = new Color(2.9f, 2.25f, 1.35f, 1f);
            starOuterColor = new Color(2.25f, 1.05f, 0.28f, 1f);
            sparkColor = new Color(2.55f, 1.3f, 0.36f, 1f);
        }
    }

    [Serializable]
    public sealed class Stage4RetreatAirflowLayer
    {
        public bool enabled, followPullbackStart, continuousPreview;
        public float startOffset, duration, customStartTime, customEndTime;
        public float movePower, pitchOffsetDeg;
        public Texture2D windTextureOverride, noiseTextureOverride;
        public Vector3 originOffset;
        public float tileU, tileV, flowSpeed, softnessLod;
        public float crossSpread, bottomFlare, sheetWidth, startDepth;
        public float pushBackDepth, wingNearBias, startOffsetY, endOffsetY;
        public float retreatSpreadX;
        public float centerLead, edgeNoiseAmp, retreatSoftness, lateCenterOpen;
        public float fadeInRatio, fadeOutStart;
        public float wideStrength, cloudStrength, detailStrength, fineStrength;
        public float mistStrength, cutThreshold, distortStrength, crestGlow;
        public float surgeHold, surgeFill, additiveGlow;
        public float maxBrightness, opacity;
        [ColorUsage(false, true)] public Color coreColor, midColor, wingColor;

        public Stage4RetreatAirflowLayer() => ApplyDefaults();

        public void ApplyDefaults()
        {
            enabled = followPullbackStart = true;
            continuousPreview = false;
            startOffset = pitchOffsetDeg = 0f;
            duration = 0.55f;
            customStartTime = 6.20f;
            customEndTime = 6.75f;
            movePower = 1.65f;
            windTextureOverride = noiseTextureOverride = null;
            originOffset = Vector3.zero;
            tileU = 0.36f;
            tileV = 0.22f;
            flowSpeed = 3.4f;
            softnessLod = 0.65f;
            crossSpread = 0.82f;
            bottomFlare = 1.35f;
            sheetWidth = 1.85f;
            startDepth = 8f;
            pushBackDepth = 24f;
            wingNearBias = 0.55f;
            startOffsetY = 0.32f;
            endOffsetY = -1.05f;
            retreatSpreadX = 1.50f;
            centerLead = 0.24f;
            edgeNoiseAmp = 0.36f;
            retreatSoftness = 0.32f;
            lateCenterOpen = 0.68f;
            fadeInRatio = 0.02f;
            fadeOutStart = 0.76f;
            surgeHold = 0.30f;
            surgeFill = 1.15f;
            additiveGlow = 0.85f;
            wideStrength = 1.65f;
            cloudStrength = 1.55f;
            detailStrength = 0.72f;
            fineStrength = 0.75f;
            mistStrength = 0.75f;
            cutThreshold = 0.08f;
            distortStrength = 1.05f;
            crestGlow = 0.95f;
            maxBrightness = 6.5f;
            opacity = 0.96f;
            coreColor = new Color(3.85f, 3.15f, 2.05f, 1f);
            midColor = new Color(2.35f, 1.18f, 0.42f, 1f);
            wingColor = new Color(0.92f, 0.84f, 0.82f, 1f);
        }

        public void GetWindow(float pullbackStart, out float start, out float end)
        {
            start = followPullbackStart ? pullbackStart + startOffset : customStartTime;
            end = followPullbackStart ? start + Mathf.Max(0.05f, duration) : Mathf.Max(start + 0.05f, customEndTime);
        }
    }

    [Serializable]
    public struct ImpactFrame6Style
    {
        public string label;
        public bool twoToneOnly;
        public Color darkColor, midColor, lightColor;
        public float lowThreshold, highThreshold, edgeSoftness;
        public float coreFocusBoost, edgeInkMul, brushMul;
        public float slashMode, slashCount, slashSharpness, slashStrength;
        public float slashSeed, coreBurstRadius, coreBurstStrength, zoomPunch;
        public Vector2 jitter;
    }

    [Serializable]
    public sealed class Stage4ImpactFrame6Layer
    {
        public bool enabled, followPullbackStart, suppressRetreatAirflowDuringImpact, trackGiantMeteor;
        public float startOffset, customStartTime, frameRate;
        public Vector2 fallbackCenterUV;
        public float masterIntensity, lumaContrast, thresholdBias, edgeInkStrength;
        public float brushNoiseStrength, slashIntensity, zoomKickScale;
        public Texture2D scratchTextureOverride;
        public ImpactFrame6Style[] frames;

        public Stage4ImpactFrame6Layer() => ApplyDefaults();

        public void ApplyDefaults()
        {
            enabled = followPullbackStart = suppressRetreatAirflowDuringImpact = trackGiantMeteor = true;
            startOffset = thresholdBias = 0f;
            customStartTime = 6.20f;
            frameRate = 24f;
            fallbackCenterUV = new Vector2(0.5f, 0.56f);
            masterIntensity = slashIntensity = zoomKickScale = 1f;
            lumaContrast = 1.28f;
            edgeInkStrength = 1.35f;
            brushNoiseStrength = 0.16f;
            scratchTextureOverride = null;
            frames = DefaultFrames();
        }

        private static Color RGB(int rgb) => new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255);

        private static ImpactFrame6Style Style(string label, int dark, int mid, int light, float low, float high, float soft,
            float mode, float count, float sharp, float strength, float seed, float radius, float burst, float zoom, float x, float y)
        {
            return new ImpactFrame6Style
            {
                label = label, twoToneOnly = mode == 0f, darkColor = RGB(dark), midColor = RGB(mid), lightColor = RGB(light),
                lowThreshold = low, highThreshold = high, edgeSoftness = soft, coreFocusBoost = 0.08f, edgeInkMul = 1f, brushMul = 1f,
                slashMode = mode, slashCount = count, slashSharpness = sharp, slashStrength = strength, slashSeed = seed,
                coreBurstRadius = radius, coreBurstStrength = burst, zoomPunch = zoom, jitter = new Vector2(x, y)
            };
        }

        private static ImpactFrame6Style[] DefaultFrames()
        {
            return new[]
            {
                Style("黑白闪", 0x030303, 0x030303, 0xFDFDF9, 0.48f, 1f, 0.015f, 0f, 8f, 2.4f, 1.05f, 0.13f, 0.22f, 0.45f, 0.035f, 0.004f, -0.003f),
                Style("水墨绿橙", 0x113B22, 0xF55E0B, 0xF7EED8, 0.34f, 0.56f, 0.025f, 1f, 16f, 3.2f, 0.95f, 0.37f, 0.26f, 0.50f, 0.018f, -0.003f, 0.004f),
                Style("黑金赤红", 0x050304, 0xC8141C, 0xFFE47A, 0.45f, 0.70f, 0.022f, 2f, 22f, 3.6f, 1.15f, 0.59f, 0.34f, 0.95f, 0.045f, 0.005f, 0.003f),
                Style("黑白红漫画", 0x050406, 0xDC1524, 0xFFFDF4, 0.40f, 0.63f, 0.014f, 2f, 28f, 4.8f, 1.25f, 0.77f, 0.30f, 1.05f, 0.055f, -0.005f, -0.004f),
                Style("红底黑剪影", 0x0B0608, 0xF2434A, 0xFFF4F0, 0.42f, 0.87f, 0.018f, 2f, 14f, 3.4f, 0.85f, 0.91f, 0.20f, 0.75f, 0.025f, 0.003f, -0.004f),
                Style("黑白闪收尾", 0x020202, 0x020202, 0xFFFFFF, 0.50f, 1f, 0.012f, 0f, 7f, 2.2f, 1.15f, 0.64f, 0.26f, 0.55f, 0.060f, -0.004f, 0.005f)
            };
        }

        public void EnsureFramesValid()
        {
            if (frames != null && frames.Length == 6) return;
            var restored = DefaultFrames();
            if (frames != null) Array.Copy(frames, restored, Mathf.Min(frames.Length, 6));
            frames = restored;
        }

        public void GetWindow(float pullbackStart, out float start, out float end)
        {
            start = followPullbackStart ? pullbackStart + startOffset : customStartTime;
            end = start + 6f / Mathf.Clamp(frameRate, 4f, 120f);
        }
    }

    [Serializable]
    public sealed class Stage4BoomCrownLayer
    {
        public bool enabled, continuousFlow, showInStage3;
        public bool followPullbackWindow, holdToShotEnd;
        public float startOffset, duration, customStartTime, customEndTime;
        public float boomAnimDuration, startExpand, fadeInRatio, fadeOutDuration;
        public float endExpand, bottomExpandMul, expandPower, innerLag;
        public float minRingWidth, startHeightScale, endHeightScale;
        public float rushTowardCam, nearCameraFade, latTravel;
        public float followCamera, pitchDeg, yawOffsetDeg;
        public Vector3 originOffset;
        public float bottomRadius, topRadius, height, arcAngleDeg;
        public float depthScale, flarePower, heightPower, radiusJitter;
        public float latMin, latMax, latMinSoft, latMaxSoft;
        public float edgeNoiseAmp;
        public Texture2D windTextureOverride, noiseTextureOverride;
        public int radialRepeatU, windTilePerSpike;
        public float repeatV, burstSpeed, noiseLod, distortStrength;
        public float spikeShape, spikeWidth, spikeJitter;
        public float wideStrength, cloudStrength, detailStrength, fineStrength;
        public float rootCoreStrength, cutThreshold, softDepthFade;
        [ColorUsage(false, true)] public Color coreColor, midColor, edgeColor;
        public float additiveGlow, maxBrightness, opacity;

        public Stage4BoomCrownLayer() => ApplyDefaults();

        public void ApplyDefaults()
        {
            enabled = true;
            continuousFlow = true;
            showInStage3 = false;
            followPullbackWindow = true;
            holdToShotEnd = false;
            startOffset = 0f;
            duration = 0.85f;
            customStartTime = 6.20f;
            customEndTime = 7.05f;
            boomAnimDuration = 0.78f;
            startExpand = 0.25f;
            endExpand = 3.4f;
            bottomExpandMul = 6.5f;
            expandPower = 1.65f;
            innerLag = 2.25f;
            minRingWidth = 36f;
            rushTowardCam = 18f;
            nearCameraFade = 5.5f;
            startHeightScale = 0.72f;
            endHeightScale = 1.35f;
            latTravel = 0.12f;
            fadeInRatio = 0.03f;
            fadeOutDuration = 0.22f;
            followCamera = 1f;
            originOffset = new Vector3(0f, -3.2f, 54f);
            pitchDeg = 0f;
            yawOffsetDeg = 0f;
            bottomRadius = 12f;
            topRadius = 115f;
            height = 26f;
            arcAngleDeg = 360f;
            depthScale = 0.58f;
            flarePower = 0.75f;
            heightPower = 1.28f;
            radiusJitter = 0.14f;
            latMin = 0.0f;
            latMax = 0.94f;
            latMinSoft = 0.12f;
            latMaxSoft = 0.18f;
            edgeNoiseAmp = 0.24f;
            windTextureOverride = null;
            noiseTextureOverride = null;
            radialRepeatU = 8;
            windTilePerSpike = 1;
            repeatV = 0.38f;
            burstSpeed = 3.2f;
            noiseLod = 0.75f;
            distortStrength = 0.72f;
            spikeShape = 0.90f;
            spikeWidth = 1.12f;
            spikeJitter = 0.65f;
            wideStrength = 1.65f;
            cloudStrength = 1.35f;
            detailStrength = 0.65f;
            fineStrength = 0.28f;
            rootCoreStrength = 0.45f;
            cutThreshold = 0.10f;
            softDepthFade = 0.5f;
            coreColor = new Color(3.6f, 2.95f, 1.75f, 1f);
            midColor = new Color(2.85f, 1.52f, 0.38f, 1f);
            edgeColor = new Color(2.15f, 0.72f, 0.14f, 1f);
            additiveGlow = 0.85f;
            maxBrightness = 7.5f;
            opacity = 0.94f;
        }

        public void GetWindow(float stage3Start, float pullbackStart, float shotEnd, out float start, out float end)
        {
            start = followPullbackWindow ? pullbackStart + startOffset : customStartTime;
            end = followPullbackWindow ? (holdToShotEnd ? shotEnd : start + Mathf.Max(0.05f, duration)) : customEndTime;
            if (showInStage3) start = Mathf.Min(start, stage3Start);
        }
    }

    [Serializable]
    public sealed class Stage4EndExposureLayer
    {
        public bool enabled, followShotEnd, trackMeteorBottom;
        public float leadTimeBeforeEnd, customStartTime, customEndTime;
        public float masterIntensity, surgePower, holdEndFadeOut, bottomRadiusRatio;
        public Vector2 centerOffsetUV, fallbackCenterUV;
        public float startRadius, endRadius, startCoreRadius, endCoreRadius;
        public float widthScale, upwardBias, maxExposureBoost;
        public float radialBlurStrength, radialHighlightBias;
        public float rayStrength, rayCount, raySharpness, raySpinSpeed;
        public float coreGlow, midGlow, outerGlow;
        public float whiteoutStart, whiteoutPower, whiteoutStrength, maxHdrClamp;
        [ColorUsage(false, true)] public Color coreColor, midColor, outerColor;

        public Stage4EndExposureLayer() => ApplyDefaults();

        public void ApplyDefaults()
        {
            enabled = true;
            followShotEnd = true;
            leadTimeBeforeEnd = 0.62f;
            customStartTime = 7.18f;
            customEndTime = 7.80f;
            surgePower = 1.95f;
            holdEndFadeOut = 0f;
            trackMeteorBottom = true;
            bottomRadiusRatio = 0.94f;
            centerOffsetUV = new Vector2(0f, -0.02f);
            fallbackCenterUV = new Vector2(0.5f, 0.28f);
            startRadius = 0.28f;
            endRadius = 2.15f;
            startCoreRadius = 0.11f;
            endCoreRadius = 0.88f;
            widthScale = 1.48f;
            upwardBias = 0.42f;
            maxExposureBoost = 5.2f;
            radialBlurStrength = 0.22f;
            radialHighlightBias = 0.55f;
            rayStrength = 0.85f;
            rayCount = 14f;
            raySharpness = 2.2f;
            raySpinSpeed = 0.35f;
            coreGlow = 2.4f;
            midGlow = 1.55f;
            outerGlow = 0.95f;
            whiteoutStart = 0.58f;
            whiteoutPower = 1.65f;
            whiteoutStrength = 2.6f;
            maxHdrClamp = 24f;
            masterIntensity = 1.0f;
            coreColor = new Color(4.8f, 4.35f, 3.25f, 1f);
            midColor = new Color(3.35f, 1.95f, 0.68f, 1f);
            outerColor = new Color(2.25f, 0.78f, 0.15f, 1f);
        }

        public void GetWindow(float shotEnd, out float start, out float end)
        {
            start = followShotEnd ? Mathf.Max(0f, shotEnd - Mathf.Max(0.05f, leadTimeBeforeEnd)) : customStartTime;
            end = followShotEnd ? shotEnd : Mathf.Max(start + 0.05f, customEndTime);
        }
    }

    [Serializable]
    public sealed class Stage4EndExplosionFramesLayer
    {
        public bool enabled = true, followShotEnd = true, holdLastFrame = true, coverAspect = true;
        public float frameRate = 24f, endOffset, customStartTime = 7.46f;
        public float opacity = 1f, brightness = 1f, contrast = 1f;
        public float fadeInDuration, fadeOutDuration, zoomPerFrame, jitterAmplitude;
        public Texture2D[] frames = new Texture2D[8];
        public int ActiveFrameCount
        {
            get
            {
                int count = 0;
                for (int i = 0; i < Mathf.Min(8, frames?.Length ?? 0); i++)
                    if (frames[i]) count++;
                return count;
            }
        }

        public Texture2D GetActiveFrame(int index)
        {
            for (int i = 0; i < Mathf.Min(8, frames?.Length ?? 0); i++)
            {
                if (!frames[i]) continue;
                if (index == 0) return frames[i];
                index--;
            }
            return null;
        }

        public void GetWindow(float shotEnd, out float start, out float end)
        {
            float span = ActiveFrameCount / Mathf.Clamp(frameRate, 4f, 60f);
            if (followShotEnd)
            {
                end = Mathf.Max(0.05f, shotEnd + endOffset);
                start = Mathf.Max(0f, end - span);
            }
            else
            {
                start = Mathf.Max(0f, customStartTime);
                end = start + span;
            }
        }
    }

    [Serializable]
    public sealed class GiantMeteorTrack
    {
        public Stage4EndExplosionFramesLayer stage4EndExplosionFrames = new Stage4EndExplosionFramesLayer();
        [SerializeField, HideInInspector] private bool stage4EndExplosionFramesInitialized;

        public void EnsureStage4EndExplosionFrames(bool reset = false)
        {
            if (stage4EndExplosionFrames == null || !stage4EndExplosionFramesInitialized || reset)
            {
                var oldFrames = stage4EndExplosionFrames?.frames;
                stage4EndExplosionFrames = new Stage4EndExplosionFramesLayer();
                if (oldFrames != null) stage4EndExplosionFrames.frames = oldFrames;
                stage4EndExplosionFramesInitialized = true;
            }
        }

        public Stage4EndExposureLayer stage4EndExposure = new Stage4EndExposureLayer();
        [SerializeField, HideInInspector] private bool stage4EndExposureInitialized;

        public void EnsureStage4EndExposure(bool reset = false)
        {
            if (stage4EndExposure == null) stage4EndExposure = new Stage4EndExposureLayer();
            else if (!stage4EndExposureInitialized || reset) stage4EndExposure.ApplyDefaults();
            stage4EndExposureInitialized = true;
        }

        public Stage4BoomCrownLayer stage4BoomCrown = new Stage4BoomCrownLayer();
        [SerializeField, HideInInspector] private bool stage4BoomCrownInitialized;
        [SerializeField, HideInInspector] private bool stage4BoomCrownV2Initialized;
        [SerializeField, HideInInspector] private bool stage4BoomCrownV3Initialized;

        public void EnsureStage4BoomCrown(bool reset = false)
        {
            if (stage4BoomCrown == null) stage4BoomCrown = new Stage4BoomCrownLayer();
            else if (!stage4BoomCrownInitialized || !stage4BoomCrownV2Initialized || !stage4BoomCrownV3Initialized || reset) stage4BoomCrown.ApplyDefaults();
            stage4BoomCrownInitialized = stage4BoomCrownV2Initialized = stage4BoomCrownV3Initialized = true;
        }

        public Stage4ImpactFrame6Layer stage4ImpactFrame6 = new Stage4ImpactFrame6Layer();
        [SerializeField, HideInInspector] private bool stage4ImpactFrame6Initialized;

        public void EnsureStage4ImpactFrame6(bool reset = false)
        {
            if (stage4ImpactFrame6 == null) stage4ImpactFrame6 = new Stage4ImpactFrame6Layer();
            else if (!stage4ImpactFrame6Initialized || reset) stage4ImpactFrame6.ApplyDefaults();
            stage4ImpactFrame6Initialized = true;
            stage4ImpactFrame6.EnsureFramesValid();
        }

        public Stage4RetreatAirflowLayer stage4RetreatAirflow = new Stage4RetreatAirflowLayer();
        [SerializeField, HideInInspector] private bool stage4RetreatAirflowInitialized;
        [SerializeField, HideInInspector] private bool stage4RetreatAirflowV2Initialized;
        public void EnsureStage4RetreatAirflow(bool reset = false)
        {
            if (stage4RetreatAirflow == null) stage4RetreatAirflow = new Stage4RetreatAirflowLayer();
            else if (!stage4RetreatAirflowInitialized || !stage4RetreatAirflowV2Initialized || reset) stage4RetreatAirflow.ApplyDefaults();
            stage4RetreatAirflowInitialized = stage4RetreatAirflowV2Initialized = true;
        }

        public Stage4WindParticlesLayer stage4WindParticles = new Stage4WindParticlesLayer();
        [SerializeField, HideInInspector] private bool stage4WindParticlesInitialized;
        [SerializeField, HideInInspector] private bool stage4WindParticlesExtrasInitialized;
        public void EnsureStage4WindParticles(bool reset = false)
        {
            if (stage4WindParticles == null) stage4WindParticles = new Stage4WindParticlesLayer();
            else if (!stage4WindParticlesInitialized || reset) stage4WindParticles.ApplyDefaults();
            else if (!stage4WindParticlesExtrasInitialized) stage4WindParticles.ResetVariations();
            stage4WindParticlesExtrasInitialized = true;
            stage4WindParticlesInitialized = true;
        }

        public bool enabled = true;
        public float startTime = 1.38f;
        public float endTime = 5.07f;

        [Tooltip("屏幕空间巨型陨石组件（场景根物体「陨石」上的 CloudEyeScreenSpaceMeteor；留空自动查找绑定）")]
        public CloudEyeScreenSpaceMeteor targetMeteor;

        [Tooltip("编辑模式拖进度条/预览播放时实时预览巨型陨石显现与自转（保存/切 Play/编译/禁用时 100% 无损还原）")]
        public bool previewInEditMode = true;

        [Tooltip("爆炸前及轨道区间外自动隐藏巨型陨石")]
        public bool hideOutsideWindow = true;

        [Tooltip("屏幕高度占比倍率曲线（乘在陨石组件自身「屏幕高度占比」上；1.0 = 完全保留你在陨石上调好的比例）")]
        public AnimationCurve scaleMultiplierCurve = CreateDefaultScaleCurve();

        [Tooltip("轨道附加屏幕偏移（叠加在陨石组件自身「屏幕微调偏移」上）")]
        public Vector2 viewportOffsetDelta = Vector2.zero;

        [Header("切场后 Stage-2 压顶巨型天体构图（不影响 3.05s 前的仰望顶空）")]
        [Tooltip("开启后，在切场时刻自动将巨型陨石切换为低垂压顶的庞大圆弧天体（复刻星铁云洞压顶视觉）")]
        public bool stage2OverrideEnabled = true;
        [Tooltip("自动与『切场弧线拉镜』的起始秒数同步（默认 3.05s）；取消勾选可手动指定切换时刻")]
        public bool stage2SyncWithCameraCut = true;
        [Min(0f)] public float stage2SwitchTime = 3.05f;
        [Tooltip("巨型陨石球心的世界天空仰角（度；越低越往下压，>90° 往头顶略后方退从而把底弧再往上抬起且不缩小宏大弧面）")]
        [Range(20f, 125f)] public float stage2ElevationDeg = 90f;
        [Tooltip("切场后巨型陨石额外上移微调（度；正值把底弧再往画面上方抬一点点，默认 +5.5°）")]
        [Range(-25f, 60f)] public float stage2LiftDegrees = 5.5f;
        [Tooltip("巨型陨石视觉半张角（度；越大越遮天蔽日、底部圆弧越宽广平缓，推荐 44°~54°）")]
        [Range(12f, 64f)] public float stage2AngularRadiusDeg = 46f;
        [Tooltip("相对切场视野中心的水平左右偏角（度）")]
        [Range(-45f, 45f)] public float stage2YawOffsetDeg = 0f;
        [Tooltip("切场后至轨道结束期间，巨型陨石继续缓缓往下压的仰角幅度（度；0=完全悬停不动）")]
        [Range(-15f, 25f)] public float stage2DescentDegrees = 3.5f;
        [Tooltip("切场后至轨道结束期间，巨型陨石继续压近放大的倍率增量（如 0.08 = 尾段再涨 8%）")]
        [Range(-0.3f, 0.5f)] public float stage2ScaleGrowth = 0.06f;
        [Tooltip("切场后强制纯实体渲染（关闭体积云与金光覆盖，100% 杜绝透底玻璃感；取消勾选后才使用下方 3 条云融合滑条）")]
        public bool stage2PureSolidEntity = true;
        [Tooltip("切场后独立覆盖前景体积云遮挡与洞口金光包裹强度（全 0 = 纯实体不透云）")]
        public bool stage2OverrideCloudComposite = true;
        [Range(0f, 1f)] public float stage2CloudOcclusion = 0f;
        [Range(0f, 2f)] public float stage2GlowWrap = 0f;
        [Range(0f, 0.85f)] public float stage2AerialHaze = 0f;

        [Header("切场后 Stage-2 漩涡云环独立适配（绝不动 3.05s 前全局风暴参数！）")]
        [Tooltip("开启后，仅在切场（>=3.05s）时临时撑开并前移/压低超级风暴漩涡云，让亮橙翻卷云壁清晰露在巨型陨石底弧外围与下方，完全不影响前半段构图")]
        public bool stage2StormCloudOverride = true;
        [Tooltip("切场后风暴整体半径倍率（调小可把整个椭圆云洞的前唇与后唇一起完整收进视野；>1 撑开云壁）")]
        [Range(0.3f, 3.2f)] public float stage2StormRadiusMultiplier = 1.65f;
        [Tooltip("切场后额外涡眼半径增量（仅切场后生效，微调洞口亮环贴合陨石底弧，绝不破坏前半段涡眼大小）")]
        [Range(-0.35f, 0.45f)] public float stage2StormEyeRadiusBoost = 0.06f;
        [Tooltip("切场后风暴中心沿切场水平前向的前移距离（米；正值把漩涡亮环往前铺进画面中上部）")]
        [Range(-15000f, 20000f)] public float stage2StormCenterForwardOffset = 3200f;
        [Tooltip("切场后风暴云底高度偏移（米；负值整体压低云环，让金橙翻卷云壁压进巨型陨石下方视野）")]
        [Range(-8000f, 6000f)] public float stage2StormBottomHeightOffset = -2200f;
        [Tooltip("切场后漏斗下垂增量（米；增强漩涡云壁低垂立体层次）")]
        [Range(-2500f, 3500f)] public float stage2StormFunnelDroopAdd = 600f;
        [Tooltip("切场后漩涡云壁金橙发光额外增益（点亮陨石底弧外围那一圈火云环）")]
        [Range(-30f, 80f)] public float stage2StormGlowBoost = 18f;
        [Tooltip("是否在指定时刻后独立覆写风暴云外圈云裙外扩（outerSkirtSpread），绝不改动全局资产与前半段效果")]
        public bool stage2OverrideOuterSkirtSpread = true;
        [Tooltip("风暴云裙外扩覆写生效时间（秒，默认 3.06s 起生效）")]
        [Min(0f)] public float stage2OuterSkirtSpreadTime = 3.06f;
        [Tooltip("生效后风暴云外圈云裙的外缘扩散范围（0 = 完全关闭云裙外扩）")]
        [Range(0f, 1.5f)] public float stage2StormOuterSkirtSpread = 0f;
        [Tooltip("切场后风暴中心 XZ 自动对齐巨型陨石在云层的投影中心（让风暴云环 360° 同心环绕陨石，前侧云自然落到陨石前方）")]
        public bool stage2AlignStormToMeteor = true;
        [Tooltip("对齐陨石后的风暴中心前后微调距离（米；0=严格同心，正值再往前推、负值往后拉）")]
        [Range(-15000f, 15000f)] public float stage2StormAlignOffsetForward = 0f;
        [Tooltip("复用风暴云前侧半圈自然遮挡陨石近端（零额外云层计算，且远侧云不覆盖陨石杜绝透底玻璃感）")]
        public bool stage2UseStormFrontCloudOcclusion = true;
        [Tooltip("前侧风暴云遮挡陨石的实度（1=厚云完全遮挡）")]
        [Range(0f, 1f)] public float stage2FrontCloudStrength = 0.95f;
        [Tooltip("前侧云遮挡分界线前后偏移（按风暴半径比例；正值盖到陨石更靠下，负值收回到顶部）")]
        [Range(-0.8f, 0.8f)] public float stage2FrontCloudCutoff = 0.08f;
        [Tooltip("前侧云边缘给陨石叠加的柔和洞口火光勾边")]
        [Range(0f, 1.5f)] public float stage2FrontCloudGlowWrap = 0.28f;
        [Tooltip("切场前（<3.05s 仰视纯风暴镜头）完全跳过不可见的外围普通云采样并压缩步进区间，切场后自动恢复")]
        public bool stage1SkipNormalClouds = true;
        [Tooltip("切场后启用《地平线》式四合一无缝融合：外沿多频噪声撕裂 + 高度平滑落回普通云壳 + 密度/着色无缝接轨（绝不影响 3.05s 前构图）")]
        public bool stage2SeamlessCloudMerge = true;
        [Tooltip("切场后风暴最外沿的多频噪声侵蚀撕裂强度（越大越参差自然、无圆盘感）")]
        [Range(0f, 1.6f)] public float stage2EdgeErosionStrength = 1.0f;
        [Tooltip("切场后风暴外圈云底/云顶平滑落回普通云壳高度的贴合强度（1 = 完全消除上下两层悬空断层）")]
        [Range(0f, 1f)] public float stage2HeightMergeStrength = 1.0f;

        [Header("切场后 Stage-3 主陨石压顶构图（仅位置与机位，不影响前 5.07s）")]
        public bool stage3Enabled = false;
        public bool stage3EnableMeteorVfx = true;
        [Range(-60f, 60f)] public float stage3VaporTiltDeg = 20f; // 正值将气浪南极往前倾压回底弧边缘
        [Range(0f, 5f)] public float stage3BottomGlowStrength = 1.0f;
        [Range(0f, 3f)] public float stage3BloomIntensity = 1.1f;
        [Range(0.3f, 0.96f)] public float stage3BloomScatter = 0.85f;
        public Color stage3BloomTint = new Color(1f, 0.64f, 0.24f, 1f);
        [Range(-30f, 80f)] public float stage3StormGlowBoost = 8f;
        public bool stage3ReuseDescentPost = true;
        [Range(0f, 1.5f)] public float stage3PostIntensity = 0.75f;
        public bool stage3ReuseCameraShake = true;
        [Range(0f, 2f)] public float stage3CameraShakeMultiplier = 0.55f;
        [Range(0f, 3f)] public float stage3CameraShakeRamp = 1.35f;
        public bool stage3LavaFlow = true, stage3DisableGroundShadows = true;
        public bool stage3ReuseGround = true;
        public bool stage3DetailedGround = true, stage3FloatEnabled = true;
        [Range(0, 360)] public int stage3GroundDetailCount = 90;
        [SerializeField, HideInInspector] private bool stage3GroundDetailCountInitialized;
        [Range(0.15f, 1f)] public float stage3GroundBaseScale = 0.45f;
        [SerializeField, HideInInspector] private bool stage3GroundBaseScaleInitialized;

        public void EnsureStage3GroundDetail()
        {
            if (!stage3GroundDetailCountInitialized)
            {
                stage3GroundDetailCount = 90;
                stage3GroundDetailCountInitialized = true;
            }
            if (!stage3GroundBaseScaleInitialized)
            {
                stage3GroundBaseScale = 0.45f;
                stage3GroundBaseScaleInitialized = true;
            }
        }

        [Range(0f, 8f)] public float stage3FloatHeight = 2.2f;
        [Range(0f, 1f)] public float stage3FloatVariation = 0.75f;
        [Range(0f, 3f)] public float stage3FloatSmall = 1.4f;
        [Range(0f, 0.8f)] public float stage3FloatDelay = 0.35f;
        [Range(0.4f, 3f)] public float stage3FloatPower = 1.35f;
        [Range(0f, 45f)] public float stage3FloatRotation = 14f;
        [Range(2f, 16f)] public float stage3FloatGuard = 7.5f;
        [Range(0f, 3f)] public float stage3LavaGlow = 1f;
        [HideInInspector] public float stage3FractureStrength = 1f, stage3CrackWidth = 1f;
        public bool stage3KeepRidges = true, stage3PeakRidges = true;
        [Range(0f, 3f)] public float stage3SlabLift = 1f, stage3RidgeLift = 1f;
        public float stage3FloatRiseEndTime = 5.61f;
        [Range(0f, 0.6f)] public float stage3FloatHoverDrift = 0.12f;
        [Range(0f, 75f)] public float stage3FloatFaceCamDeg = 38f;
        [Range(0f, 1f)] public float stage3FloatEmberKeep = 0.12f;
        [Range(0f, 1f)] public float stage3FloatScaleVariation = 0.55f;
        [Range(0f, 0.7f)] public float stage3FloatFlatRatio = 0.3f;
        [Range(1f, 2.5f)] public float stage3FloatFlatWidth = 1.65f;
        [Range(0.15f, 1f)] public float stage3FloatFlatThickness = 0.32f;

        public void EnsureFloatSettings()
        {
            if (stage3FloatFlatWidth > 0f || stage3FloatFlatThickness > 0f) return; // 旧场景整组缺失，保留用户手调的零值。
            stage3FloatRiseEndTime = 5.61f;
            stage3FloatHoverDrift = 0.12f;
            stage3FloatFaceCamDeg = 38f;
            stage3FloatEmberKeep = 0.12f;
            stage3FloatScaleVariation = 0.55f;
            stage3FloatFlatRatio = 0.3f;
            stage3FloatFlatWidth = 1.65f;
            stage3FloatFlatThickness = 0.32f;
        }

        //--------------------第三镜起飞粒子与胶片颗粒--------------------
        public static int RisingCount(int count, float multiplier) =>
            Mathf.Clamp(Mathf.RoundToInt(Mathf.Clamp(count, 40, 900) * Mathf.Clamp(multiplier, 0.1f, 4f)), 40, 3600);

        [Range(0.1f, 4f)] public float stage3RisingDensityMultiplier = 1f;
        [Range(0f, 1.5f)] public float stage3RisingRockSizeRandom = 0.65f;
        [Range(0f, 1.5f)] public float stage3RisingStarSizeRandom = 0.50f;
        [Range(0f, 1.2f)] public float stage3RisingSpeedRandom = 0.37f;
        [Range(0f, 1f)] public float stage3RisingHeightRandom = 0.42f;
        [Range(0.35f, 2.5f)] public float stage3RisingRisePower = 0.86f;
        [SerializeField, HideInInspector] private bool stage3RisingExtrasInitialized;

        public void EnsureStage3RisingExtras(bool reset = false)
        {
            if (stage3RisingExtrasInitialized && !reset) return;
            stage3RisingDensityMultiplier = 1f;
            stage3RisingRockSizeRandom = 0.65f;
            stage3RisingStarSizeRandom = 0.50f;
            stage3RisingSpeedRandom = 0.37f;
            stage3RisingHeightRandom = 0.42f;
            stage3RisingRisePower = 0.86f;
            stage3RisingExtrasInitialized = true;
        }

        public bool stage3RisingParticlesEnabled = true;
        public bool stage3RisingParticlesContinuousFlow = true;
        public int stage3RisingParticleCount = 360;
        public int stage3RisingParticleSeed = 2026;
        public float stage3RisingVisibleRatio = 1f;
        public Vector3 stage3RisingOriginOffset = Vector3.zero;
        public float stage3RisingRockRatio = 0.34f;
        public Vector2 stage3RisingRockDepth = new Vector2(5f, 28f);
        public Vector2 stage3RisingStarDepth = new Vector2(5.5f, 44f);
        public float stage3RisingRockSpreadX = 11f;
        public float stage3RisingRockHeight = 5.8f;
        public float stage3RisingRockSpeed = 0.28f;
        public float stage3RisingRockSize = 0.13f;
        public float stage3RisingRockSpin = 1.8f;
        public float stage3RisingRockRimStrength = 0.85f;
        public float stage3RisingRockOpacity = 0.95f;
        public Color stage3RisingRockShadowColor = new Color(0.13f, 0.085f, 0.065f, 1f);
        public Color stage3RisingRockLitColor = new Color(0.36f, 0.23f, 0.14f, 1f);
        [ColorUsage(false, true)] public Color stage3RisingRockRimColor = new Color(1.45f, 0.78f, 0.28f, 1f);
        public float stage3RisingStarSpreadX = 20f;
        public float stage3RisingStarHeight = 14.5f;
        public float stage3RisingStarSpeed = 0.36f;
        public float stage3RisingStarSize = 0.16f;
        public float stage3RisingStarCrossRatio = 0.38f;
        public float stage3RisingStarDiamondRatio = 0.34f;
        public float stage3RisingStarTwinkle = 0.42f;
        public float stage3RisingSparkStretch = 3.2f;
        public float stage3RisingStarBrightness = 1.35f;
        public float stage3RisingOutwardDrift = 2.4f;
        public float stage3RisingSwayAmp = 0.65f;
        public float stage3RisingSoftDepth = 0.35f;
        public float stage3RisingNearFade = 6.5f;
        [ColorUsage(false, true)] public Color stage3RisingStarCoreColor = new Color(2.9f, 2.25f, 1.35f, 1f);
        [ColorUsage(false, true)] public Color stage3RisingStarOuterColor = new Color(2.25f, 1.05f, 0.28f, 1f);
        [ColorUsage(false, true)] public Color stage3RisingSparkColor = new Color(2.55f, 1.3f, 0.36f, 1f);
        public bool stage3FilmGrainEnabled = true;
        public UnityEngine.Rendering.Universal.FilmGrainLookup stage3FilmGrainType = UnityEngine.Rendering.Universal.FilmGrainLookup.Medium1;
        [Range(0f, 1f)] public float stage3FilmGrainIntensity = 0.28f, stage3FilmGrainResponse = 0.45f;
        public bool UseStage3Grain => stage3FilmGrainEnabled && stage3FilmGrainIntensity > 0.001f;

        public void EnsureStage3ParticlesAndGrain()
        {
            EnsureStage3RisingExtras();
            if (stage3RisingParticleCount > 0) return;
            ResetStage3RisingParticles();
            stage3FilmGrainEnabled = true;
            stage3FilmGrainType = UnityEngine.Rendering.Universal.FilmGrainLookup.Medium1;
            stage3FilmGrainIntensity = 0.28f;
            stage3FilmGrainResponse = 0.45f;
        }

        public void ResetStage3RisingParticles()
        {
            EnsureStage3RisingExtras(true);
            stage3RisingParticlesEnabled = true;
            stage3RisingParticlesContinuousFlow = true;
            stage3RisingParticleCount = 360;
            stage3RisingParticleSeed = 2026;
            stage3RisingVisibleRatio = 1f;
            stage3RisingOriginOffset = Vector3.zero;
            stage3RisingRockRatio = 0.34f;
            stage3RisingRockDepth = new Vector2(5f, 28f);
            stage3RisingStarDepth = new Vector2(5.5f, 44f);
            stage3RisingRockSpreadX = 11f;
            stage3RisingRockHeight = 5.8f;
            stage3RisingRockSpeed = 0.28f;
            stage3RisingRockSize = 0.13f;
            stage3RisingRockSpin = 1.8f;
            stage3RisingRockRimStrength = 0.85f;
            stage3RisingRockOpacity = 0.95f;
            stage3RisingRockShadowColor = new Color(0.13f, 0.085f, 0.065f, 1f);
            stage3RisingRockLitColor = new Color(0.36f, 0.23f, 0.14f, 1f);
            stage3RisingRockRimColor = new Color(1.45f, 0.78f, 0.28f, 1f);
            stage3RisingStarSpreadX = 20f;
            stage3RisingStarHeight = 14.5f;
            stage3RisingStarSpeed = 0.36f;
            stage3RisingStarSize = 0.16f;
            stage3RisingStarCrossRatio = 0.38f;
            stage3RisingStarDiamondRatio = 0.34f;
            stage3RisingStarTwinkle = 0.42f;
            stage3RisingSparkStretch = 3.2f;
            stage3RisingStarBrightness = 1.35f;
            stage3RisingOutwardDrift = 2.4f;
            stage3RisingSwayAmp = 0.65f;
            stage3RisingSoftDepth = 0.35f;
            stage3RisingNearFade = 6.5f;
            stage3RisingStarCoreColor = new Color(2.9f, 2.25f, 1.35f, 1f);
            stage3RisingStarOuterColor = new Color(2.25f, 1.05f, 0.28f, 1f);
            stage3RisingSparkColor = new Color(2.55f, 1.3f, 0.36f, 1f);
        }

        public bool stage3WindEnabled = true;
        public bool stage3WindContinuousFlow = true;
        public Texture2D stage3WindTexture;
        public Texture2D stage3WindNoiseTexture;
        public Vector3 stage3WindOriginOffset = new Vector3(0f, -2.0f, 16f);
        [Range(0.5f, 20f)] public float stage3WindBottomRadius = 3.8f;
        [Range(0f, 1.5f)] public float stage3WindInnerJitter = 0.75f;
        [Range(0f, 100f)] public float stage3WindCenterDepth = 30f;
        [Range(10f, 120f)] public float stage3WindTopRadius = 48f;
        [Range(10f, 100f)] public float stage3WindHeight = 30f;
        [Range(120f, 360f)] public float stage3WindArcAngleDeg = 250f;
        [Range(0f, 1.2f)] public float stage3WindDepthScale = 0.55f;
        [Range(0f, 0.6f)] public float stage3WindFlattenAmount = 0.32f;
        [Range(0.1f, 10f)] public float stage3WindSpeed = 1.0f;
        [Range(0.25f, 3f)] public float stage3WindWideTileU = 0.78f;
        [Range(0f, 2.5f)] public float stage3WindWideStrength = 1.10f;
        [Range(0f, 2.5f)] public float stage3WindCloudStrength = 0.95f;
        [Range(0f, 1.5f)] public float stage3WindDetailStrength = 0.78f;
        [Range(0f, 2f)] public float stage3WindFineStrength = 0.42f;
        [Range(0f, 1.5f)] public float stage3WindMistStrength = 0.32f;
        [Range(0.02f, 0.65f)] public float stage3WindCutThreshold = 0.22f;
        public Color stage3WindNearColor = new Color(1.0f, 0.94f, 0.84f, 1f);
        public Color stage3WindFarColor = new Color(0.84f, 0.80f, 0.85f, 1f);
        [Range(0f, 1f)] public float stage3WindOpacity = 0.52f;

        //--------------------第三镜贴地金色气浪--------------------
        public bool stage3GroundWaveEnabled = true;
        public bool stage3GroundWaveContinuousFlow = true;
        public Texture2D stage3GroundWaveStyleTexture;
        public Texture2D stage3GroundWaveControlTexture;
        public Vector3 stage3GroundWaveOriginOffset = new Vector3(0f, -2.6f, 34f);
        [Range(0f, 10f)] public float stage3GroundWaveCenterGap = 1.4f;
        [Range(2f, 50f)] public float stage3GroundWaveWingWidth = 6.2f;
        [Range(0.3f, 8f)] public float stage3GroundWaveInnerHeight = 1.5f;
        [Range(2f, 25f)] public float stage3GroundWaveOuterHeight = 6.2f;
        [Range(-10f, 12f)] public float stage3GroundWaveBaseLift = 0f;
        [Range(0.5f, 3f)] public float stage3GroundWaveUpCurvePower = 1.65f;
        [Range(0f, 80f)] public float stage3GroundWaveSweepForward = 32f;
        [Range(-6f, 12f)] public float stage3GroundWaveCurlBack = 2.6f;
        [Range(0.2f, 8f)] public float stage3GroundWaveBackLayerDepth = 1.6f;
        [Range(0f, 1.5f)] public float stage3GroundWaveCrestSwell = 0.65f;
        [Range(0.1f, 6f)] public float stage3GroundWaveSpeed = 1.35f;
        [Range(0.3f, 4f)] public float stage3GroundWaveStyleTileU = 1.15f;
        [Range(0.3f, 5f)] public float stage3GroundWaveNoiseTileU = 1.45f;
        [Range(0f, 1f)] public float stage3GroundWaveStyleBalance = 0.5f;
        [Range(0f, 1.5f)] public float stage3GroundWaveDistortStrength = 0.62f;
        [Range(0f, 1.2f)] public float stage3GroundWaveErosionStrength = 0.42f;
        [Range(0f, 1f)] public float stage3GroundWaveRegionMaskStrength = 0.28f;
        [Range(0f, 1.5f)] public float stage3GroundWaveDetailStrength = 0.65f;
        [Range(0.05f, 0.75f)] public float stage3GroundWaveCutThreshold = 0.30f;
        [Range(0.015f, 0.35f)] public float stage3GroundWaveEdgeSoftness = 0.07f;
        [Range(0f, 1.5f)] public float stage3GroundWaveDustFringeStrength = 0.45f;
        [Range(0f, 2f)] public float stage3GroundWaveBottomEdgeNoise = 0.85f;
        [ColorUsage(false, true)] public Color stage3GroundWaveCoreColor = new Color(1.30f, 1.15f, 0.84f, 1f);
        public Color stage3GroundWaveMidColor = new Color(1.00f, 0.72f, 0.28f, 1f);
        public Color stage3GroundWaveShadowColor = new Color(0.76f, 0.34f, 0.11f, 1f);
        public Color stage3GroundWaveGroundEdgeColor = new Color(0.42f, 0.16f, 0.06f, 1f);
        public Color stage3GroundWaveBackDustColor = new Color(0.92f, 0.56f, 0.34f, 1f);
        [Range(0f, 1f)] public float stage3GroundWaveBackDustOpacity = 0.48f;
        [Range(0f, 1f)] public float stage3GroundWaveOpacity = 0.94f;
        [ColorUsage(false, true)] public Color stage3GroundWaveSunLightColor = new Color(2.20f, 1.72f, 0.98f, 1f);
        [Range(0f, 8f)] public float stage3GroundWaveSunLightIntensity = 1.60f;
        [Range(0f, 8f)] public float stage3GroundWaveSunRimStrength = 1.80f;
        [Range(0.1f, 1.5f)] public float stage3GroundWaveSunWrap = 0.55f;
        [Range(0.1f, 1.5f)] public float stage3GroundWaveBottomLightScale = 0.50f;
        [Range(0.5f, 6f)] public float stage3GroundWaveTopLightScale = 1.85f;
        [Range(0f, 0.75f)] public float stage3GroundWaveLightStartV = 0.18f;
        [Range(0.4f, 4f)] public float stage3GroundWaveLightPower = 1.35f;
        [Range(0.8f, 16f)] public float stage3GroundWaveMaxBrightness = 6.0f;
        public bool stage3GroundWaveLinkMeteorHeight = true;
        [Range(0f, 1.5f)] public float stage3GroundWaveMeteorHighLight = 0.48f;
        [Range(0.5f, 8f)] public float stage3GroundWaveMeteorLowLight = 2.60f;
        [Range(0.2f, 1.0f)] public float stage3GroundWaveMeteorHighY = 0.75f;
        [Range(0.0f, 0.9f)] public float stage3GroundWaveMeteorLowY = 0.48f;
        [Range(0.3f, 4f)] public float stage3GroundWaveMeteorLightPower = 1.15f;
        [HideInInspector] public bool stage3GroundWaveHeightLinkInitialized;

        [Range(0f, 10f)] public float stage3GroundWaveSoftDepthFade = 2.8f;
        [Range(0f, 1.5f)] public float stage3GroundWaveContactGlow = 0.35f;
        [SerializeField, HideInInspector] private bool stage3ContactInitialized;
        [Range(0f, 1f)] public float stage3GroundWarmStrength = 0.65f;
        [Range(0f, 1.5f)] public float stage3GroundSunRim = 0.45f;
        public Color stage3HorizonFogColor = new Color(0.96f, 0.54f, 0.26f);
        public Vector2 stage3HorizonFogRange = new Vector2(26f, 95f);

        public void EnsureStage3GroundWaveLighting()
        {
            if (!stage3ContactInitialized)
            {
                stage3GroundWaveSoftDepthFade = 2.8f;
                stage3GroundWaveContactGlow = 0.35f;
                stage3ContactInitialized = true;
            }
            if (stage3GroundWaveTopLightScale <= 0.001f && stage3GroundWaveBottomLightScale <= 0.001f)
            {
                stage3GroundWaveBottomLightScale = 0.50f;
                stage3GroundWaveTopLightScale = 1.85f;
                stage3GroundWaveLightStartV = 0.18f;
                stage3GroundWaveLightPower = 1.35f;
            }
            if (!stage3GroundWaveHeightLinkInitialized)
            {
                stage3GroundWaveLinkMeteorHeight = true;
                stage3GroundWaveMeteorHighLight = 0.48f;
                stage3GroundWaveMeteorLowLight = 2.60f;
                stage3GroundWaveMeteorHighY = 0.75f;
                stage3GroundWaveMeteorLowY = 0.48f;
                stage3GroundWaveMeteorLightPower = 1.15f;
                stage3GroundWaveHeightLinkInitialized = true;
            }
        }

        //--------------------第三镜背景陨石雨--------------------
        public bool stage3BgRainEnabled = true;
        [Range(0f, 1f)] public float stage3BgRainPostInfluence = 0.3f;
        public bool stage3BgRainContinuousFlow = true;
        [HideInInspector] public bool stage3BgRainUseLayerCounts = false;
        [HideInInspector] [Range(0, 48)] public int stage3BgRainMidCount = 20;
        [HideInInspector] [Range(0, 64)] public int stage3BgRainFarCount = 30;
        public int stage3BgRainSeed = 307;
        [HideInInspector] [Range(0.1f, 4f)] public float stage3BgRainBrightness = 1.25f;
        [HideInInspector] [Range(0f, 1f)] public float stage3BgRainOpacity = 0.88f;
        [HideInInspector] public Color stage3BgRainMidTint = new Color(1.00f, 0.86f, 0.58f, 1f);
        [HideInInspector] public Color stage3BgRainFarTint = new Color(0.92f, 0.66f, 0.42f, 1f);
        [HideInInspector] [Range(0.1f, 3f)] public float stage3BgRainFallSpeed = 0.72f;
        [HideInInspector] [Range(0.06f, 1.8f)] public float stage3BgRainWidthScale = 0.34f;
        [HideInInspector] [Range(0.4f, 5f)] public float stage3BgRainLengthScale = 1.65f;
        [HideInInspector] [Range(0.25f, 1.0f)] public float stage3BgRainHalfWidth = 0.62f;
        [HideInInspector] [Range(0f, 18f)] public float stage3BgRainMaxTiltDeg = 4f;
        [HideInInspector] [Range(1.02f, 1.8f)] public float stage3BgRainDepthMul = 1.15f;
        public Stage3BgRainLayer stage3BgRainMid = Stage3BgRainLayer.DefaultMid;
        public Stage3BgRainLayer stage3BgRainFar = Stage3BgRainLayer.DefaultFar;
        [HideInInspector] public bool stage3BgRainLayersInitialized;

        public void EnsureStage3RainLayers()
        {
            if (stage3BgRainLayersInitialized) return;
            stage3BgRainMid = Stage3BgRainLayer.DefaultMid;
            stage3BgRainFar = Stage3BgRainLayer.DefaultFar;
            stage3BgRainLayersInitialized = true;
        }

        public Color stage3BgRainTrailTint = new Color(1f, 0.84f, 0.58f, 1f);
        [Range(0.05f, 3f)] public float stage3BgRainTrailSpeed = 1f;
        public bool stage3BgRainTrailEnabled = true;
        [Range(0f, 1f)] public float stage3BgRainTrailRatio = 0.55f;
        [Range(0.2f, 2.5f)] public float stage3BgRainTrailWidthScale = 0.75f;
        [Range(0.2f, 2.5f)] public float stage3BgRainTrailLength = 1.15f;
        [Range(0.1f, 3f)] public float stage3BgRainTrailBrightness = 0.85f;
        [Range(0f, 1f)] public float stage3BgRainTrailOpacity = 0.62f;
        [Range(0.8f, 6f)] public float stage3BgRainTrailFireScale = 2.4f;
        [Min(0f)] public float stage3StartTime = 5.07f;
        [Min(0f)] public float stage3EndTime = 7.0f;
        [Range(0.05f, 4f)] public float stage3TimeScale = 1f;
        public bool stage3TimeScaleAffectStage4 = false;
        public bool stage3TimeScaleAffectsContinuousFlow = true;
        [SerializeField, HideInInspector] private bool stage3TimeScaleInitialized;

        public void EnsureStage3TimeScale(bool reset = false)
        {
            if (!stage3TimeScaleInitialized || reset)
            {
                stage3TimeScale = 1f;
                stage3TimeScaleAffectStage4 = false;
                stage3TimeScaleAffectsContinuousFlow = true;
                stage3TimeScaleInitialized = true;
            }
            stage3TimeScale = Mathf.Clamp(stage3TimeScale, 0.05f, 4f);
        }

        [Range(5f, 130f)] public float stage3ElevationStartDeg = 88f;
        [Range(5f, 130f)] public float stage3ElevationEndDeg = 80f;
        [Range(8f, 66f)] public float stage3AngularRadiusStartDeg = 54f;
        [Range(8f, 66f)] public float stage3AngularRadiusEndDeg = 60f;
        [Range(-45f, 45f)] public float stage3YawOffsetDeg = 0f;
        [Range(0.25f, 5f)] public float stage3DescentPower = 2.0f; // 1=匀速，>1 缓入加速坠落
        public bool stage3CameraEnabled = true;
        [Range(-85f, 45f)] public float stage3CameraPitchDeg = -14f; // Unity X 欧拉角，负值抬头
        [Range(-45f, 45f)] public float stage3CameraYawOffsetDeg = 0f;
        [Range(20f, 135f)] public float stage3CameraFov = 90f;
        public Vector3 stage3CameraOffset = Vector3.zero; // 水平局部偏移，X 右、Y 上、Z 前

        //--------------------第四镜气浪--------------------
        public bool stage4ShowRadialRays = true, stage4ShowLatitudeRings = true;
        //--------------------第四镜碎裂地面与远景雾--------------------
        [SerializeField, HideInInspector] private bool stage4GroundUnifiedInitialized;
        [Range(0.2f, 2f)] public float stage4NearBaseDensity = 1.0f; // 近处基础板块密度
        [Range(0.15f, 1.5f)] public float stage4FarBaseDensity = 0.40f; // 远处基础板块密度
        [Range(0, 500)] public int stage4NearDetailCount = 240; // 近处细碎石数量
        [Range(0, 300)] public int stage4FarDetailCount = 15; // 远处细碎石数量
        public Vector2 stage4DepthTransitionRange = new Vector2(20f, 125f); // 近景→远景平滑渐变距离（米，相对第四镜相机前方）
        [Range(0f, 1.5f)] public float stage4NearCrackScale = 1.0f; // 近处碎裂程度倍率
        [Range(0f, 1.5f)] public float stage4FarCrackScale = 0.85f; // 远处碎裂程度倍率
        [Range(0f, 3f)] public float stage4NearFloatScale = 1.25f; // 近处起飞高度倍率
        [Range(0f, 3f)] public float stage4FarFloatScale = 0.45f; // 远处起飞高度倍率
        [Range(-0.5f, 0.5f)] public float stage4FloatDepthDelay = 0f; // 远近起飞错峰（>0 近先远后，<0 远先近后，0 不按远近延迟）

        public void EnsureStage4UnifiedGround(bool reset = false)
        {
            if (stage4GroundUnifiedInitialized && !reset) return;
            stage4NearBaseDensity = 1.0f;
            stage4FarBaseDensity = 0.40f;
            stage4NearDetailCount = 240;
            stage4FarDetailCount = 15;
            stage4DepthTransitionRange = new Vector2(20f, 125f);
            stage4NearCrackScale = 1.0f;
            stage4FarCrackScale = 0.85f;
            stage4NearFloatScale = 1.25f;
            stage4FarFloatScale = 0.45f;
            stage4FloatDepthDelay = 0f;
            if (reset || stage4GroundFarExtend < 75f) stage4GroundFarExtend = 85f;
            stage4GroundUnifiedInitialized = true;
        }

        [SerializeField, HideInInspector] private bool stage4GroundInitialized;
        public bool stage4GroundEnabled;
        [Range(0, 500)] public int stage4GroundDetailCount = 280;
        [SerializeField, HideInInspector] private bool stage4GroundDetailCountInitialized;
        [Range(0.15f, 1f)] public float stage4GroundFarBaseScale = 0.35f;
        [SerializeField, HideInInspector] private bool stage4GroundFarBaseScaleInitialized;

        public void EnsureStage4GroundDetail(bool reset = false)
        {
            if (!stage4GroundDetailCountInitialized || reset)
            {
                stage4GroundDetailCount = 280;
                stage4GroundDetailCountInitialized = true;
            }
            if (!stage4GroundFarBaseScaleInitialized || reset)
            {
                stage4GroundFarBaseScale = 0.35f;
                stage4GroundFarBaseScaleInitialized = true;
            }
        }

        public float stage4GroundBackExtend;
        public float stage4GroundSideExtend;
        public float stage4GroundFarExtend = 85f;
        public float stage4GroundMinCrack;
        public float stage4GroundMinLavaHeat;
        public float stage4GroundFloatHeightMul;
        public float stage4GroundSlabLiftMul;
        public float stage4GroundChunkScaleMul;
        public float stage4GroundLavaGlowMul;
        public float stage4GroundFloatGuard;
        public Vector2 stage4HorizonFogRange;
        public Color stage4HorizonFogColor;
        public float stage4GroundWarmStrength;
        public float stage4GroundSunRim;

        [SerializeField, HideInInspector] private bool stage4GroundTimingInitialized;
        [SerializeField, HideInInspector] private bool stage4GroundIntactDefaultsInitialized;
        public bool stage4GroundStartIntactAll = false;
        [Range(0f, 1f)] public float stage4GroundStartCrack = 0f;
        [Range(0f, 2f)] public float stage4GroundStartLavaHeat = 0f;
        [Range(0f, 3f)] public float stage4GroundStartSlabLift = 1f;
        public float stage4GroundCrackStartTime = 6.38f;
        public float stage4GroundCrackEndTime = 7.15f;
        [Range(0.3f, 4f)] public float stage4GroundCrackPower = 1.25f;
        [Range(0f, 0.75f)] public float stage4GroundCrackSpreadDelay = 0.35f;
        public float stage4GroundFloatStartTime = 6.60f;
        public float stage4GroundFloatEndTime = 7.72f;
        [Range(0.3f, 4f)] public float stage4GroundFloatPower = 1.35f;
        [Range(0f, 0.8f)] public float stage4GroundFloatDelay = 0.45f;
        [SerializeField, HideInInspector] private bool stage4GroundSideFloatInitialized;
        [Range(0f, 0.75f)] public float stage4GroundSideFirstDelay = 0.45f; // 中间延迟起飞幅度（>0 时两侧先起、中间后起）
        [Range(0.2f, 1.8f)] public float stage4GroundCenterWidth = 0.78f; // 中间让道走廊宽度（按相机水平透视张角 dx/dz）
        [Range(0f, 1.5f)] public float stage4GroundCenterHeightScale = 0.22f; // 中间走廊浮空高度倍率（压低防挡主陨石，0=中间不起飞）
        [Range(0.5f, 2.5f)] public float stage4GroundSideHeightBoost = 1.35f; // 左右两侧浮空高度倍率（先抬高形成前景框）

        public void EnsureStage4GroundTiming(bool reset = false)
        {
            if (!stage4GroundIntactDefaultsInitialized || reset)
            {
                stage4GroundStartCrack = 0f;
                stage4GroundStartLavaHeat = 0f;
                stage4GroundStartSlabLift = 1f;
                stage4GroundStartIntactAll = false;
                stage4GroundIntactDefaultsInitialized = true;
            }
            if (!stage4GroundSideFloatInitialized || reset)
            {
                stage4GroundSideFirstDelay = 0.45f;
                stage4GroundCenterWidth = 0.78f;
                stage4GroundCenterHeightScale = 0.22f;
                stage4GroundSideHeightBoost = 1.35f;
                stage4GroundSideFloatInitialized = true;
            }
            if (stage4GroundTimingInitialized && !reset) return;
            stage4GroundCrackStartTime = 6.38f;
            stage4GroundCrackEndTime = 7.15f;
            stage4GroundCrackPower = 1.25f;
            stage4GroundCrackSpreadDelay = 0.35f;
            stage4GroundFloatStartTime = 6.60f;
            stage4GroundFloatEndTime = 7.72f;
            stage4GroundFloatPower = 1.35f;
            stage4GroundFloatDelay = 0.45f;
            stage4GroundTimingInitialized = true;
        }

        [SerializeField, HideInInspector] private bool stage4ShatterInitialized;
        public bool stage4ShatterEnabled = true; // 开启后开场呈大岩板，随时间动态裂开崩解成子块
        [Range(1, 6)] public int stage4ShatterNearPieces = 4; // 近处每块母大板最多崩解成的子块数
        [Range(1, 4)] public int stage4ShatterFarPieces = 2; // 远处每块母大板最多崩解成的子块数
        [Range(0f, 1f)] public float stage4ShatterRatio = 0.82f; // 会发生二次崩解的母大板占比
        public float stage4ShatterStartTime = 6.48f; // 开始动态裂开崩解时间（秒）
        public float stage4ShatterEndTime = 7.55f; // 完成崩解时间（秒）
        [Range(0.3f, 4f)] public float stage4ShatterPower = 1.25f; // 崩解曲线幂次
        [Range(0f, 0.8f)] public float stage4ShatterDelay = 0.40f; // 母块间崩解错峰幅度
        [Range(0f, 2.5f)] public float stage4ShatterGap = 1.0f; // 次级裂缝张开倍率
        [Range(0f, 6f)] public float stage4ShatterBurstSpread = 1.65f; // 崩解时子块向外弹散距离（米）
        [Range(0f, 90f)] public float stage4ShatterTumbleDeg = 36f; // 崩解时子块额外打散翻滚角（°）
        [Range(0f, 4f)] public float stage4ShatterGlowBoost = 0.50f; // 新裂口瞬间灼热熔岩闪光强度
        public Vector2 stage4ThicknessRange = new Vector2(1.25f, 4.50f); // 第四镜石头厚度范围（最薄 / 最厚，米）
        [Range(0f, 1f)] public float stage4ThicknessRandom = 0.72f; // 石头厚度随机差异度（0=按块大小，1=强随机）
        [SerializeField, HideInInspector] private bool stage4ShatterV2Initialized;
        [Range(0.3f, 2.0f)] public float stage4FloatThicknessScale = 1.05f; // 第四镜浮空厚度保持倍率（取代原硬编码 0.392 压扁）
        [Range(0f, 1f)] public float stage4RockRootJag = 0.45f; // 石块底面粗糙岩根与龙骨起伏强度（0=平底，越大底面越嶙峋立体）
        [Range(1.5f, 10f)] public float stage4BedDepth = 4.5f; // 第四镜底部岩浆床下沉深度（米，给厚石块留出深渊断崖空间）
        [Range(0f, 0.65f)] public float stage4ShatterCascade = 0.36f; // 同母块内子块逐块剥离错峰（边缘小块先崩，重块后倾倒）
        [Range(0f, 60f)] public float stage4ShatterPryDeg = 28f; // 崩解瞬间沿裂缝反向撬动掰开角（°）
        [Range(0f, 2f)] public float stage4ShatterHeave = 0.65f; // 裂前应力拱起与碎块高低错落起伏强度
        [Range(0f, 0.85f)] public float stage4ShatterMidAirRatio = 0.40f; // 先整块离地、在半空二次崩解的母板占比
        [Range(0f, 1f)] public float stage4MassInertia = 0.75f; // 轻重块惯性差异（轻薄碎角高飞快翻，厚重巨块沉稳滞后）
        [Range(0.15f, 1.5f)] public float stage4RockBrightness = 0.48f; // 第四镜石块整体明度（压暗成厚重焦岩，拉开与主陨石对比）
        [Range(0.1f, 1.0f)] public float stage4WallDarkness = 0.32f; // 第四镜断崖侧壁暗度
        [Range(0f, 2.0f)] public float stage4SlabEmberScale = 0.32f; // 第四镜碎石裂口/底边自发光倍率
        [Range(0.1f, 2.0f)] public float stage4BedBrightness = 0.48f; // 第四镜底部岩浆床亮度倍率（压掉发白过曝）

        public void EnsureStage4Shatter(bool reset = false)
        {
            if (!stage4ShatterInitialized || reset)
            {
                stage4ShatterEnabled = true;
                stage4ShatterNearPieces = 4;
                stage4ShatterFarPieces = 2;
                stage4ShatterRatio = 0.82f;
                stage4ShatterStartTime = 6.48f;
                stage4ShatterPower = 1.25f;
                stage4ShatterDelay = 0.40f;
                stage4ShatterGap = 1.0f;
                stage4ShatterInitialized = true;
            }
            if (stage4ShatterV2Initialized && !reset) return;
            stage4ThicknessRange = new Vector2(1.25f, 4.50f);
            stage4ThicknessRandom = 0.72f;
            stage4FloatThicknessScale = 1.05f;
            stage4RockRootJag = 0.45f;
            stage4BedDepth = 4.5f;
            stage4ShatterEndTime = 7.55f;
            stage4ShatterBurstSpread = 1.65f;
            stage4ShatterTumbleDeg = 36f;
            stage4ShatterGlowBoost = 0.50f;
            stage4ShatterCascade = 0.36f;
            stage4ShatterPryDeg = 28f;
            stage4ShatterHeave = 0.65f;
            stage4ShatterMidAirRatio = 0.40f;
            stage4MassInertia = 0.75f;
            stage4RockBrightness = 0.48f;
            stage4WallDarkness = 0.32f;
            stage4SlabEmberScale = 0.32f;
            stage4BedBrightness = 0.48f;
            stage4ShatterV2Initialized = true;
        }

        public void EnsureStage4Ground(bool reset = false)
        {
            EnsureStage4Shatter(reset);
            EnsureStage4UnifiedGround(reset);
            EnsureStage4GroundDetail(reset);
            EnsureStage4GroundTiming(reset);
            if (stage4GroundInitialized && !reset) return;
            stage4GroundEnabled = true;
            stage4GroundBackExtend = 78f;
            stage4GroundSideExtend = 64f;
            stage4GroundFarExtend = 85f;
            stage4GroundMinCrack = .78f;
            stage4GroundMinLavaHeat = .68f;
            stage4GroundFloatHeightMul = 2f;
            stage4GroundSlabLiftMul = 1.25f;
            stage4GroundChunkScaleMul = 1.18f;
            stage4GroundLavaGlowMul = 1.2f;
            stage4GroundFloatGuard = 8.5f;
            stage4HorizonFogRange = new Vector2(65f, 220f);
            stage4HorizonFogColor = stage3HorizonFogColor;
            stage4GroundWarmStrength = stage3GroundWarmStrength;
            stage4GroundSunRim = stage3GroundSunRim;
            stage4GroundInitialized = true;
        }

        //--------------------第四镜底部金色气浪--------------------
        public Stage4SmokeWaveLayer stage4SmokeWaveMid = new Stage4SmokeWaveLayer();
        public Stage4SmokeWaveLayer stage4SmokeWaveEdge = new Stage4SmokeWaveLayer();
        [SerializeField, HideInInspector] private bool stage4SmokeWavesInitialized;

        public void ResetStage4SmokeWave(bool edgeLayer)
        {
            var layer = new Stage4SmokeWaveLayer();
            layer.ApplyPreset(edgeLayer);
            if (edgeLayer) stage4SmokeWaveEdge = layer;
            else stage4SmokeWaveMid = layer;
        }

        public void EnsureStage4SmokeWaves(bool reset = false)
        {
            if (!stage4SmokeWavesInitialized || reset || stage4SmokeWaveMid == null) ResetStage4SmokeWave(false);
            if (!stage4SmokeWavesInitialized || reset || stage4SmokeWaveEdge == null) ResetStage4SmokeWave(true);
            stage4SmokeWavesInitialized = true;
        }

        [SerializeField, HideInInspector] private bool stage4GroundWaveInitialized;
        public bool stage4GroundWaveEnabled;
        public float stage4GroundWaveFollowCamera;
        public Vector3 stage4GroundWaveOriginOffset;
        public float stage4GroundWaveCenterGap;
        public float stage4GroundWaveWingWidth;
        public float stage4GroundWaveSweepForward;
        public float stage4GroundWaveInnerHeight;
        public float stage4GroundWaveOuterHeight;
        public float stage4GroundWaveBaseLift;
        public float stage4GroundWaveUpCurvePower;
        public float stage4GroundWaveCurlBack;
        public float stage4GroundWaveBackLayerDepth;
        [Range(0.1f, 1f)] public float stage4GroundWaveTailFadeStart = 0.56f;
        [Range(0.05f, 0.8f)] public float stage4GroundWaveTailFadeSoftness = 0.36f;
        [Range(0f, 1.5f)] public float stage4GroundWaveTailFadeNoiseAmp = 0.55f;
        [Range(0f, 1.5f)] public float stage4GroundWaveTailFadeErode = 0.75f;
        [SerializeField, HideInInspector] private bool stage4GroundWaveTailFadeInitialized;
        public float stage4GroundWaveOpacity;
        public float stage4GroundWaveSoftDepthFade;
        public Color stage4GroundWaveSunLightColor;
        public float stage4GroundWaveSunLightIntensity;
        public float stage4GroundWaveSunRimStrength;
        public float stage4GroundWaveMaxBrightness;

        public void SyncStage4GroundWaveColor()
        {
            EnsureStage3GroundWaveLighting();
            stage4GroundWaveSunLightColor = stage3GroundWaveSunLightColor;
            stage4GroundWaveSunLightIntensity = stage3GroundWaveSunLightIntensity;
            stage4GroundWaveSunRimStrength = stage3GroundWaveSunRimStrength;
            stage4GroundWaveMaxBrightness = stage3GroundWaveMaxBrightness;
        }

        public void EnsureStage4GroundWaveTailFade(bool reset = false)
        {
            if (stage4GroundWaveTailFadeInitialized && !reset) return;
            stage4GroundWaveTailFadeStart = 0.56f;
            stage4GroundWaveTailFadeSoftness = 0.36f;
            stage4GroundWaveTailFadeNoiseAmp = 0.55f;
            stage4GroundWaveTailFadeErode = 0.75f;
            stage4GroundWaveTailFadeInitialized = true;
        }

        public void EnsureStage4GroundWave(bool reset = false)
        {
            EnsureStage4GroundWaveTailFade(reset);
            if (stage4GroundWaveInitialized && !reset) return;
            stage4GroundWaveEnabled = true;
            stage4GroundWaveFollowCamera = 1f;
            stage4GroundWaveOriginOffset = new Vector3(0f, -4.5f, 72f);
            stage4GroundWaveCenterGap = 16f;
            stage4GroundWaveWingWidth = 36f;
            stage4GroundWaveSweepForward = 64f;
            stage4GroundWaveInnerHeight = 3.6f;
            stage4GroundWaveOuterHeight = 23f;
            stage4GroundWaveBaseLift = -2f;
            stage4GroundWaveUpCurvePower = 2.2f;
            stage4GroundWaveCurlBack = -3.2f;
            stage4GroundWaveBackLayerDepth = 2.6f;
            stage4GroundWaveOpacity = .96f;
            stage4GroundWaveSoftDepthFade = 4f;
            SyncStage4GroundWaveColor();
            stage4GroundWaveInitialized = true;
        }

        //--------------------第四镜起飞小碎石与星点粒子--------------------
        [Range(0.1f, 4f)] public float stage4RisingDensityMultiplier = 1f;
        [Range(0f, 3f)] public float stage4RisingRockSpeed = 0.28f;
        [Range(0f, 3f)] public float stage4RisingStarSpeed = 0.36f;
        [Range(0f, 1.5f)] public float stage4RisingRockSizeRandom = 0.65f;
        [Range(0f, 1.5f)] public float stage4RisingStarSizeRandom = 0.50f;
        [Range(0f, 1.2f)] public float stage4RisingSpeedRandom = 0.37f;
        [Range(0f, 1f)] public float stage4RisingHeightRandom = 0.42f;
        [Range(0.35f, 2.5f)] public float stage4RisingRisePower = 0.86f;
        [SerializeField, HideInInspector] private bool stage4RisingExtrasInitialized;

        public void EnsureStage4RisingExtras(bool reset = false)
        {
            EnsureStage3RisingExtras();
            if (stage4RisingExtrasInitialized && !reset) return;
            stage4RisingDensityMultiplier = 1f;
            stage4RisingRockSpeed = stage3RisingRockSpeed;
            stage4RisingStarSpeed = stage3RisingStarSpeed;
            stage4RisingRockSizeRandom = stage3RisingRockSizeRandom;
            stage4RisingStarSizeRandom = stage3RisingStarSizeRandom;
            stage4RisingSpeedRandom = stage3RisingSpeedRandom;
            stage4RisingHeightRandom = stage3RisingHeightRandom;
            stage4RisingRisePower = stage3RisingRisePower;
            stage4RisingExtrasInitialized = true;
        }

        [SerializeField, HideInInspector] private bool stage4RisingParticlesInitialized;
        public bool stage4RisingParticlesEnabled;
        public float stage4RisingFollowCamera;
        public Vector3 stage4RisingOriginOffset;
        public float stage4RisingVisibleRatio;
        public float stage4RisingRockRatio;
        public Vector2 stage4RisingRockDepth;
        public Vector2 stage4RisingStarDepth;
        public float stage4RisingRockSpreadX;
        public float stage4RisingRockHeight;
        public float stage4RisingStarSpreadX;
        public float stage4RisingStarHeight;
        public float stage4RisingRockSize;
        public float stage4RisingStarSize;
        public float stage4RisingOutwardDrift;
        public float stage4RisingSwayAmp;
        public float stage4RisingNearFade;
        public float stage4RisingStarBrightness;
        public float stage4RisingRockOpacity;

        public void EnsureStage4RisingParticles(bool reset = false)
        {
            EnsureStage4RisingExtras(reset);
            if (stage4RisingParticlesInitialized && !reset) return;
            stage4RisingParticlesEnabled = true;
            stage4RisingFollowCamera = 1f;
            stage4RisingOriginOffset = new Vector3(0f, 0f, 0f);
            stage4RisingVisibleRatio = 1f;
            stage4RisingRockRatio = .36f;
            stage4RisingRockDepth = new Vector2(8f, 58f);
            stage4RisingStarDepth = new Vector2(9f, 88f);
            stage4RisingRockSpreadX = 32f;
            stage4RisingRockHeight = 15f;
            stage4RisingStarSpreadX = 58f;
            stage4RisingStarHeight = 36f;
            stage4RisingRockSize = .28f;
            stage4RisingStarSize = .32f;
            stage4RisingOutwardDrift = 5.5f;
            stage4RisingSwayAmp = 1.2f;
            stage4RisingNearFade = 8.5f;
            stage4RisingStarBrightness = 1.55f;
            stage4RisingRockOpacity = .95f;
            stage4RisingParticlesInitialized = true;
        }

        //--------------------第四镜辐射风带--------------------
        [SerializeField, HideInInspector] private bool stage4RadialWindInitialized;
        public bool stage4WindEnabled;
        public float stage4WindFollowCamera;
        public float stage4WindPitchDeg;
        public Vector3 stage4WindOriginOffset;
        public float stage4WindBottomRadius;
        public float stage4WindInnerJitter;
        public float stage4WindCenterDepth;
        public float stage4WindTopRadius;
        public float stage4WindHeight;
        public float stage4WindArcAngleDeg;
        public float stage4WindDepthScale;
        public float stage4WindFlattenAmount;
        public float stage4WindWideTileU;
        public float stage4WindOpacity;
        public float stage4WindWideStrength;
        public float stage4WindCloudStrength;
        public float stage4WindDetailStrength;
        public float stage4WindFineStrength;
        public float stage4WindMistStrength;
        public float stage4WindCutThreshold;
        public Color stage4WindNearColor;
        public Color stage4WindFarColor;

        public void SyncStage4RadialWindColor()
        {
            stage4WindWideStrength = stage3WindWideStrength;
            stage4WindCloudStrength = stage3WindCloudStrength;
            stage4WindDetailStrength = stage3WindDetailStrength;
            stage4WindFineStrength = stage3WindFineStrength;
            stage4WindMistStrength = stage3WindMistStrength;
            stage4WindCutThreshold = stage3WindCutThreshold;
            stage4WindNearColor = stage3WindNearColor;
            stage4WindFarColor = stage3WindFarColor;
        }

        public void EnsureStage4RadialWind(bool reset = false)
        {
            if (stage4RadialWindInitialized && !reset) return;
            stage4WindEnabled = true;
            stage4WindFollowCamera = 1f;
            stage4WindPitchDeg = -10f;
            stage4WindOriginOffset = new Vector3(0f, 4f, 38f);
            stage4WindBottomRadius = 11f;
            stage4WindInnerJitter = stage3WindInnerJitter;
            stage4WindCenterDepth = 95f;
            stage4WindTopRadius = 185f;
            stage4WindHeight = 92f;
            stage4WindArcAngleDeg = 355f;
            stage4WindDepthScale = .60f;
            stage4WindFlattenAmount = .16f;
            stage4WindWideTileU = 1.75f;
            stage4WindOpacity = .36f;
            SyncStage4RadialWindColor();
            stage4RadialWindInitialized = true;
        }

        [Range(0f, 2f)] public float stage4VaporGlowMul = 0.22f;
        [Range(0f, 2f)] public float stage4VaporBaseMul = 0.45f;
        [Range(0f, 3f)] public float stage4VaporRibbonMul = 1.30f;
        [Range(0.3f, 8f)] public float stage4VaporRibbonCap = 2f;
        public Color stage4VaporTint = new Color(1f, 0.72f, 0.56f, 1f);
        [SerializeField, HideInInspector] private bool stage4VaporInitialized;

        public void EnsureStage4Vapor()
        {
            if (stage4VaporInitialized) return;
            stage4VaporGlowMul = 0.22f;
            stage4VaporBaseMul = 0.45f;
            stage4VaporRibbonMul = 1.30f;
            stage4VaporRibbonCap = 2f;
            stage4VaporTint = new Color(1f, 0.72f, 0.56f, 1f);
            stage4VaporInitialized = true;
        }

        [Range(0f, 98f)] public float stage4RayUpperStart = 52f;
        [Range(2f, 100f)] public float stage4RayUpperEnd = 80f;
        [Range(0f, 80f)] public float stage4VaporFadeStart = 32f;
        [Range(2f, 45f)] public float stage4VaporFadeWidth = 18f;
        [Range(0f, 40f)] public float stage4VaporFadeNoiseAmp = 14f;
        [Range(1f, 16f)] public float stage4VaporFadeNoiseFreq = 5f;
        [SerializeField, HideInInspector] private bool stage4VaporFadeInitialized;

        public void EnsureStage4VaporFade()
        {
            if (stage4VaporFadeInitialized) return;
            stage4VaporFadeStart = 32f;
            stage4VaporFadeWidth = 18f;
            stage4VaporFadeNoiseAmp = 14f;
            stage4VaporFadeNoiseFreq = 5f;
            stage4VaporFadeInitialized = true;
        }

        [Range(40f, 130f)] public float stage4RingFadeStart = 88f;
        [Range(5f, 45f)] public float stage4RingFadeWidth = 18f;
        [Range(0f, 0.5f)] public float stage4RingTopFadeLift = 0.25f;
        [SerializeField, HideInInspector] private bool stage4RingRangeInitialized;

        public void EnsureStage4RingRange()
        {
            if (stage4RingRangeInitialized) return;
            stage4RingFadeStart = 88f;
            stage4RingFadeWidth = 18f;
            stage4RingTopFadeLift = 0.25f;
            stage4RingRangeInitialized = true;
        }

        [Range(-1f, 0.6f)] public float stage4BowlMinPy = -0.45f;
        [SerializeField, HideInInspector] private bool stage4BowlCeilingInitialized;

        public void EnsureStage4BowlCeiling()
        {
            if (stage4BowlCeilingInitialized) return;
            stage4BowlMinPy = -0.45f;
            stage4BowlCeilingInitialized = true;
        }

        //--------------------第四镜泛光与底光范围--------------------
        [Range(0f, 3f)] public float stage4BloomIntensity = 1.485f;
        [Range(0.3f, 0.96f)] public float stage4BloomScatter = 0.8211f;
        [Range(0f, 5f)] public float stage4BottomGlowStrength;
        [Range(6.5f, 32f)] public float stage4BottomGlowBellyPower = 12f;
        [Range(20f, 60f)] public float stage4BottomGlowCorePower = 28f;
        [Range(-0.35f, 0.85f)] public float stage4BottomGlowRimStart = 0.30f;
        [Range(0.10f, 0.80f)] public float stage4BottomGlowRimFeather = 0.45f;
        [SerializeField, HideInInspector] private bool stage4LookInitialized;
        [SerializeField, HideInInspector] private bool stage4GlowStrengthInitialized;

        public void EnsureStage4Look()
        {
            if (!stage4GlowStrengthInitialized) // 兼容已经初始化第四镜泛光的场景
            {
                stage4BottomGlowStrength = stage3BottomGlowStrength;
                stage4GlowStrengthInitialized = true;
            }
            if (stage4LookInitialized) return;
            stage4BloomIntensity = stage3BloomIntensity;
            stage4BloomScatter = stage3BloomScatter;
            stage4BottomGlowBellyPower = 12f;
            stage4BottomGlowCorePower = 28f;
            stage4BottomGlowRimStart = 0.30f;
            stage4BottomGlowRimFeather = 0.45f;
            stage4LookInitialized = true;
        }

        //--------------------第三镜后退展现陨石（6.2s 后）--------------------
        public bool stage3PullbackEnabled = true;
        [Min(0f)] public float stage3PullbackStartTime = 6.2f;
        [Min(0f)] public float stage3PullbackEndTime = 7.0f;
        [Range(0.25f, 6f)] public float stage3PullbackPower = 2.6f; // >1 快拉缓停
        public Vector3 stage3PullbackCameraOffset = new Vector3(0f, 0.5f, -22f); // 相对第三镜机位（X右 Y上 Z前，负值后退）
        [Range(-85f, 45f)] public float stage3PullbackCameraPitchDeg = -20f;
        [Range(20f, 140f)] public float stage3PullbackCameraFov = 104f;
        [Range(5f, 130f)] public float stage3PullbackElevationDeg = 60.7f;
        [Range(8f, 66f)] public float stage3PullbackAngularRadiusDeg = 50.95f;
        [Range(1f, 3f)] public float stage3PullbackWidthScale = 1.65f; // 横向撑宽倍率，保持原球体高度与机位参数不变
        [SerializeField, HideInInspector] private bool stage3PullbackInitialized;

        public Stage4CameraShakeConfig stage4CameraShake = new Stage4CameraShakeConfig();
        [SerializeField, HideInInspector] private bool stage4CameraShakeInitialized;

        public void EnsureStage4CameraShake(bool reset = false, CameraBumpySwayTrack sourceSway = null)
        {
            if (stage4CameraShakeInitialized && !reset && stage4CameraShake != null) return;
            if (stage4CameraShake == null) stage4CameraShake = new Stage4CameraShakeConfig();
            stage4CameraShake.ApplyDefaults(stage3ReuseCameraShake, stage3CameraShakeMultiplier, stage3CameraShakeRamp);
            if (sourceSway != null) stage4CameraShake.CopyFrom(sourceSway, stage3CameraShakeMultiplier, stage3CameraShakeRamp);
            stage4CameraShakeInitialized = true;
        }

        public void EnsureStage3Pullback()
        {
            if (stage3PullbackInitialized) return;
            stage3PullbackEnabled = true;
            stage3PullbackStartTime = 6.2f;
            stage3PullbackEndTime = Mathf.Max(6.25f, stage3EndTime);
            stage3PullbackPower = 2.6f;
            stage3PullbackCameraOffset = new Vector3(0f, 0.5f, -22f);
            stage3PullbackCameraPitchDeg = -20f;
            stage3PullbackCameraFov = 104f;
            stage3PullbackElevationDeg = 60.7f;
            stage3PullbackAngularRadiusDeg = 50.95f;
            stage3PullbackWidthScale = 1.65f;
            stage3PullbackInitialized = true;
        }

        //--------------------第四镜主陨石持续下降--------------------
        public bool stage4MeteorDescentEnabled = true;
        [Min(0f)] public float stage4MeteorDescentDelay = 0f; // 相对第四镜起点的延迟秒数（0=入镜即起步，避免 6.52s 停顿）
        public bool stage4MeteorDescentFollowShotEnd = true; // 自动跟随第三/四镜结束时间（拖长镜头自动延续）
        [Min(0f)] public float stage4MeteorDescentEndTime = 7.8f; // 关闭自动跟随时使用的自定义结束时间
        [Range(0f, 35f)] public float stage4MeteorDescentDegrees = 7.5f; // 第四镜期间额外下压的球心仰角（°）
        [Range(-10f, 15f)] public float stage4MeteorAngularRadiusGrowDeg = 2.0f; // 第四镜期间逼近变大的半张角（°）
        [Range(0.25f, 4f)] public float stage4MeteorDescentPower = 1.25f; // 1=匀速，>1=越近越加速压顶，<1=先快后慢
        [SerializeField, HideInInspector] private bool stage4MeteorDescentInitialized;

        public void EnsureStage4MeteorDescent(bool reset = false)
        {
            if (stage4MeteorDescentInitialized && !reset) return;
            stage4MeteorDescentEnabled = true;
            stage4MeteorDescentDelay = 0f;
            stage4MeteorDescentFollowShotEnd = true;
            stage4MeteorDescentEndTime = Mathf.Max(stage3EndTime, stage3PullbackEndTime, stage3PullbackStartTime + 0.05f);
            stage4MeteorDescentDegrees = 7.5f;
            stage4MeteorAngularRadiusGrowDeg = 2.0f;
            stage4MeteorDescentPower = 1.25f;
            stage4MeteorDescentInitialized = true;
        }

        public void ApplyStage2PressDownPreset(float cutTime = 3.05f)
        {
            stage2OverrideEnabled = true;
            stage2SyncWithCameraCut = true;
            stage2SwitchTime = cutTime;
            // 云洞圆心放相机前上方 44°（约 12km 前距），陨石球心在云洞正上方抬升 +14° 往下压，前唇完整落进顶部视野形成“前云遮顶 + 中洞露底 + 后云火环”
            stage2ElevationDeg = 44f;
            stage2LiftDegrees = 14f;
            stage2AngularRadiusDeg = 27f;
            stage2YawOffsetDeg = 0f;
            stage2DescentDegrees = 0f;
            stage2ScaleGrowth = 0f;
            stage2PureSolidEntity = true;
            stage2OverrideCloudComposite = true;
            stage2CloudOcclusion = 0f;
            stage2GlowWrap = 0f;
            stage2AerialHaze = 0f;
            stage2StormCloudOverride = true;
            stage2StormRadiusMultiplier = 0.56f;
            stage2StormEyeRadiusBoost = -0.04f;
            stage2StormCenterForwardOffset = 0f;
            stage2StormBottomHeightOffset = -2200f;
            stage2StormFunnelDroopAdd = 500f;
            stage2StormGlowBoost = 20f;
            stage2OverrideOuterSkirtSpread = true;
            stage2OuterSkirtSpreadTime = Mathf.Max(cutTime + 0.01f, 3.06f);
            stage2StormOuterSkirtSpread = 0f;
            stage2AlignStormToMeteor = true;
            stage2StormAlignOffsetForward = 0f;
            stage2UseStormFrontCloudOcclusion = true;
            stage2FrontCloudStrength = 0.96f;
            stage2FrontCloudCutoff = 0.12f;
            stage2FrontCloudGlowWrap = 0.35f;
            stage1SkipNormalClouds = true;
            stage2SeamlessCloudMerge = true;
            stage2EdgeErosionStrength = 1.0f;
            stage2HeightMergeStrength = 1.0f;
        }

        public static AnimationCurve CreateDefaultScaleCurve()
        {
            return new AnimationCurve(
                new Keyframe(0.00f, 0.28f, 0f, 5.2f),
                new Keyframe(0.14f, 0.94f, 1.2f, 0.8f),
                new Keyframe(0.35f, 1.00f, 0f, 0f),
                new Keyframe(1.00f, 1.00f, 0f, 0f)
            );
        }
    }

    [Serializable]
    public sealed class Stage4CameraShakeConfig
    {
        public bool enabled = true;
        public bool previewInEditMode = true;
        [Range(0f, 3f)] public float strength = 0.65f;
        [Range(0f, 2f)] public float startScale = 0.85f;
        [Range(0f, 3f)] public float endScale = 1.45f;
        [Range(0f, 2f)] public float pullbackKick = 0f; // 拉镜期间额外冲击震感
        [Range(0.2f, 8f)] public float swayFrequency = 2.2f;
        [Range(0.5f, 16f)] public float bumpFrequency = 7.2f;
        [Range(0f, 2f)] public float potholeIntensity = 0.72f;
        [Range(0f, 15f)] public float rollDegrees = 1.45f;
        [Range(0f, 12f)] public float pitchDegrees = 1.25f;
        [Range(0f, 10f)] public float yawDegrees = 0.80f;
        [Range(0f, 2f)] public float verticalBounce = 0.085f;
        [Range(0f, 2f)] public float lateralLurch = 0.065f;
        [Range(0f, 200f)] public float noiseSeed = 73.5f;

        public void ApplyDefaults(bool stage3Reuse = true, float stage3Mul = 0.55f, float stage3Ramp = 1.35f)
        {
            enabled = stage3Reuse;
            previewInEditMode = true;
            strength = Mathf.Clamp(stage3Mul, 0f, 3f);
            startScale = 0.85f;
            endScale = Mathf.Clamp(stage3Ramp, 0f, 3f);
            pullbackKick = 0f;
            swayFrequency = 2.2f;
            bumpFrequency = 7.2f;
            potholeIntensity = 0.72f;
            rollDegrees = 1.45f;
            pitchDegrees = 1.25f;
            yawDegrees = 0.80f;
            verticalBounce = 0.085f;
            lateralLurch = 0.065f;
            noiseSeed = 73.5f;
        }

        public void CopyFrom(CameraBumpySwayTrack sway, float mul = 1f, float ramp = 1.35f)
        {
            if (sway == null) return;
            strength = Mathf.Clamp(sway.overallStrength * mul, 0f, 3f);
            startScale = 0.85f;
            endScale = Mathf.Clamp(ramp, 0f, 3f);
            swayFrequency = sway.swayFrequency;
            bumpFrequency = sway.bumpFrequency;
            potholeIntensity = sway.potholeIntensity;
            rollDegrees = sway.rollDegrees;
            pitchDegrees = sway.pitchDegrees;
            yawDegrees = sway.yawDegrees;
            verticalBounce = sway.verticalBounce;
            lateralLurch = sway.lateralLurch;
            noiseSeed = sway.noiseSeed;
        }
    }

    [Serializable]
    public sealed class CameraBumpySwayTrack
    {
        [Tooltip("启用爆炸后陨石降临极端环境震荡（低频大地重震 + 强对流气浪冲击扰动，非高频电钻颤动）")]
        public bool enabled = true;
        [Tooltip("独立留空自动绑定主相机，也可手动指定")]
        public Camera targetCamera;
        public float startTime = 1.65f;
        public float endTime = 4.80f;
        [Tooltip("编辑模式拖动时间轴/点击播放时实时预览震荡（保存/切 Play/编译/禁用时 100% 无损归位）")]
        public bool previewInEditMode = true;

        [Header("极端环境震荡节奏（低频大地重晃 + 强气浪扰动）")]
        [Range(0f, 3f)] public float overallStrength = 1.0f;
        [Tooltip("低频重感晃动频率（Hz）：模拟大地沉重摇晃与气压倾覆感")]
        [Range(0.4f, 8f)] public float swayFrequency = 2.2f;
        [Tooltip("气浪冲击扰动频率（Hz）：约 6~9Hz 模拟极端狂风/音爆冲刷机身的紧张感")]
        [Range(0.8f, 14f)] public float bumpFrequency = 7.2f;
        [Tooltip("气浪冲击顿挫感（0 连续低频重晃 → 1.5 强音爆气浪拍击感）")]
        [Range(0f, 2f)] public float potholeIntensity = 0.72f;

        [Header("三轴压迫摇摆与机身震动幅度")]
        [Tooltip("左右倾斜翻滚角 Roll（度）：约 1.0~2.0° 呈现紧绷的极端气压倾角")]
        [Range(0f, 15f)] public float rollDegrees = 1.45f;
        [Tooltip("上下重震仰俯角 Pitch（度）")]
        [Range(0f, 12f)] public float pitchDegrees = 1.25f;
        [Tooltip("左右气压偏航角 Yaw（度）")]
        [Range(0f, 10f)] public float yawDegrees = 0.80f;
        [Tooltip("垂直大地重震位移（米）")]
        [Range(0f, 2f)] public float verticalBounce = 0.085f;
        [Tooltip("横向气浪推拽位移（米）")]
        [Range(0f, 2f)] public float lateralLurch = 0.065f;
        [Tooltip("随机震动种子")]
        [Range(0f, 200f)] public float noiseSeed = 37.5f;

        [Tooltip("整段震荡强度包络曲线（默认顺着陨石压境逐步蓄压增强，尾段平滑收束回正）")]
        public AnimationCurve envelopeCurve = CreateDefaultEnvelopeCurve();

        public static AnimationCurve CreateDefaultEnvelopeCurve()
        {
            return new AnimationCurve(
                new Keyframe(0.00f, 0.00f, 0f, 5.2f),
                new Keyframe(0.12f, 0.68f, 1.2f, 0.45f),
                new Keyframe(0.62f, 1.00f, 0.25f, -0.15f),
                new Keyframe(0.88f, 0.82f, -0.9f, -2.0f),
                new Keyframe(1.00f, 0.00f, -5.0f, 0f)
            );
        }

        public void ResetToBumpyRoadDefault(float defaultStart = 1.65f, float defaultEnd = 4.80f)
        {
            enabled = true;
            startTime = defaultStart;
            endTime = Mathf.Max(defaultStart + 0.5f, defaultEnd);
            previewInEditMode = true;
            overallStrength = 1.0f;
            swayFrequency = 2.2f;
            bumpFrequency = 7.2f;
            potholeIntensity = 0.72f;
            rollDegrees = 1.45f;
            pitchDegrees = 1.25f;
            yawDegrees = 0.80f;
            verticalBounce = 0.085f;
            lateralLurch = 0.065f;
            noiseSeed = 37.5f;
            envelopeCurve = CreateDefaultEnvelopeCurve();
        }
    }

    [Serializable]
    public sealed class MeteorDescentPostTrack
    {
        public bool enabled = true;
        public float startTime = 1.55f;
        public float endTime = 2.80f;
        [Tooltip("编辑模式拖动进度条/预览播放时实时预览陨石压境后处理")]
        public bool previewInEditMode = true;
        [Tooltip("勾选：热浪/速度线/横向炫光中心实时追踪 YHSmoke 陨石屏幕投影；取消：锁定屏幕正中 (0.5, 0.5)")]
        public bool followMeteorCenter = true;

        [Header("总体升温包络曲线")]
        [Tooltip("总体强度曲线（驱动径向模糊、边缘色散、高温热浪、暗角与颗粒，默认 1.55→2.80s 逐步压迫升温）")]
        public AnimationCurve intensityCurve = CreateDefaultIntensityCurve();
        [Tooltip("灼热高潮曲线（驱动曝光过曝、对比度收紧、暖金漫射与横向电影炫光，在 2.80s 压境覆屏时推向峰值）")]
        public AnimationCurve scorchCurve = CreateDefaultScorchCurve();

        [Header("1. 边缘径向速度模糊 + 边缘色散")]
        [Range(0f, 0.16f)] public float radialBlurStrength = 0.042f;
        [Range(0f, 0.04f)] public float chromaticSplit = 0.0075f;
        [Range(0f, 0.6f)] public float innerProtectRadius = 0.24f;
        [Range(0.05f, 0.8f)] public float innerProtectSoftness = 0.34f;

        [Header("2. 高温热浪空气畸变")]
        [Range(0f, 0.03f)] public float heatHazeStrength = 0.0075f;
        [Range(4f, 60f)] public float heatWaveFrequency = 26f;
        [Range(0f, 25f)] public float heatWaveSpeed = 8.5f;
        [Tooltip("0=全屏均匀热浪，1=集中烘烤陨石周围空气")]
        [Range(0f, 1f)] public float heatLocalFocus = 0.55f;

        [Header("3. 末日压边暗角 + 灼热过曝/对比")]
        [Range(0f, 1f)] public float vignetteStrength = 0.52f;
        [Range(0.1f, 0.9f)] public float vignetteStart = 0.44f;
        [Range(0.05f, 1.0f)] public float vignetteSoftness = 0.56f;
        public Color vignetteColor = new Color(0.12f, 0.04f, 0.02f, 1f);
        [Range(0f, 2.0f)] public float exposureBoost = 0.42f;
        [Range(0f, 1.0f)] public float contrastBoost = 0.16f;
        [Range(0f, 1.2f)] public float warmWashIntensity = 0.22f;
        [Range(0f, 1.5f)] public float coreGlowBoost = 0.28f;
        [ColorUsage(false, true)] public Color warmWashColor = new Color(1.00f, 0.62f, 0.22f, 1f);

        [Header("4. 镜头炙热横向炫光 + 高温胶片颗粒")]
        [Range(0f, 1.5f)] public float anamorphicFlareStrength = 0.38f;
        [Range(0f, 0.12f)] public float filmGrainStrength = 0.028f;

        public static AnimationCurve CreateDefaultIntensityCurve()
        {
            return new AnimationCurve(
                new Keyframe(0.00f, 0.18f, 0f, 1.25f),
                new Keyframe(0.35f, 0.55f, 0.95f, 0.95f),
                new Keyframe(0.78f, 0.92f, 0.55f, 0.35f),
                new Keyframe(1.00f, 1.00f, 0.20f, 0f)
            );
        }

        public static AnimationCurve CreateDefaultScorchCurve()
        {
            return new AnimationCurve(
                new Keyframe(0.00f, 0.08f, 0f, 0.55f),
                new Keyframe(0.45f, 0.38f, 0.95f, 1.05f),
                new Keyframe(0.80f, 0.82f, 1.10f, 0.85f),
                new Keyframe(1.00f, 1.00f, 0.55f, 0f)
            );
        }

        public void ResetToDefault(float defaultStart = 1.55f, float defaultEnd = 2.80f)
        {
            enabled = true;
            startTime = defaultStart;
            endTime = Mathf.Max(defaultStart + 0.05f, defaultEnd);
            previewInEditMode = true;
            followMeteorCenter = true;
            intensityCurve = CreateDefaultIntensityCurve();
            scorchCurve = CreateDefaultScorchCurve();
            radialBlurStrength = 0.042f;
            chromaticSplit = 0.0075f;
            innerProtectRadius = 0.24f;
            innerProtectSoftness = 0.34f;
            heatHazeStrength = 0.0075f;
            heatWaveFrequency = 26f;
            heatWaveSpeed = 8.5f;
            heatLocalFocus = 0.55f;
            vignetteStrength = 0.52f;
            vignetteStart = 0.44f;
            vignetteSoftness = 0.56f;
            vignetteColor = new Color(0.12f, 0.04f, 0.02f, 1f);
            exposureBoost = 0.42f;
            contrastBoost = 0.16f;
            warmWashIntensity = 0.22f;
            coreGlowBoost = 0.28f;
            warmWashColor = new Color(1.00f, 0.62f, 0.22f, 1f);
            anamorphicFlareStrength = 0.38f;
            filmGrainStrength = 0.028f;
        }
    }

    [Serializable]
    public sealed class CameraCutPullbackTrack
    {
        public bool enabled = true;
        public float startTime = 3.05f;
        public float endTime = 5.07f;

        [Tooltip("独立留空则自动复用主相机/震退相机")]
        public Camera targetCamera;

        [Tooltip("编辑模式拖进度条/预览播放时实时预览切场相机（保存/切 Play/编译/禁用时 100% 无损归位）")]
        public bool previewInEditMode = true;

        [Tooltip("勾选：轨道结束后停留在终点机位与广角，直到时间轴回到切场前/循环/禁用时再复位")]
        public bool holdAtEnd = true;

        [Tooltip("在 Scene 视图绘制绿色 3D 弧线轨迹与关键点（选中爆发父节点时可见）")]
        public bool drawSceneArcGizmo = true;

        //--------------------第二镜固定落点--------------------
        public bool lockEndPose = true;
        public Vector3 endPosition = new Vector3(159.3814f,-37.2285f,39.2736f);
        public Vector3 endEuler = new Vector3(-27.356f,148.555f,0.405f);
        [Range(0f,60f)] public float liftDegrees = 22f;
        [Range(0.05f,2f)] public float pitchReturnSeconds = 0.45f;
        [Range(1f,4f)] public float pullbackBoost = 2.1f;

        public float MotionAt(float u)
        {
            u = Mathf.Clamp01(u);
            if (lockEndPose) u = 1f - Mathf.Pow(1f - u,pullbackBoost); // 提前走完弧线的主要位移，保持起止点和总时长
            return motionCurve != null ? Mathf.Clamp01(motionCurve.Evaluate(u)) : u;
        }

        [Header("切场硬切机位")]
        [Tooltip("勾选：从 3.05s 震退停驻的位置无缝起飞；取消：从场景主相机原始位置起飞")]
        public bool inheritRecoilStartPosition = true;
        [Tooltip("切场瞬间的局部起点偏移（X=右，Y=上，Z=前；按切场水平朝向计算）")]
        public Vector3 startOffset = Vector3.zero;
        [Tooltip("硬切瞬间的起始仰俯角（度；负值=抬头稍微仰视，推荐 -12° ~ -22°）")]
        [Range(-65f, 35f)] public float cutPitchDegrees = -16f;
        [Tooltip("弧线结束时的目标仰俯角（度；可与起始一致，或在拉远时微微变化仰角）")]
        [Range(-65f, 35f)] public float endPitchDegrees = -18f;
        [Tooltip("相对主相机原水平朝向的左右转角偏移（度）")]
        [Range(-180f, 180f)] public float yawOffsetDegrees = 0f;
        [Tooltip("切场镜头侧倾角 Roll（度）")]
        [Range(-25f, 25f)] public float rollDegrees = 0f;

        [Header("往后往下非线性弧线位移（贝塞尔下沉拉远）")]
        [Tooltip("沿切场视线水平反方向（往后）拉远的总距离（米）")]
        [Range(0f, 160f)] public float pullbackDistance = 36f;
        [Tooltip("沿世界垂直向下（往下）下沉的总高度（米；正值往下，负值往上）")]
        [Range(-40f, 100f)] public float dropHeight = 24f;
        [Tooltip("终点相对起点的水平横向偏移（米；正右负左）")]
        [Range(-60f, 60f)] public float lateralOffset = 0f;
        [Tooltip("弧线弯曲度（正值=先陡降下沉再顺滑拉平缓退的下凹弧线；0=直线；负值=先平退再下坠）")]
        [Range(-1.5f, 1.5f)] public float arcDropBias = 0.88f;
        [Tooltip("弧线弯曲拐点在水平后退方向上的位置比例（越小前段下坠越急、后段拉平越长）")]
        [Range(0.08f, 0.92f)] public float arcKneePosition = 0.22f;
        [Tooltip("弧线中段的水平横向外甩弧度（米；正右负左）")]
        [Range(-40f, 40f)] public float lateralArcBulge = 0f;
        [Tooltip("沿 3D 弧线推进的速度节奏曲线（0=起点，1=终点；默认瞬间暴拽甩出+长惯性滑行）")]
        public AnimationCurve motionCurve = CreateWhipYankMotionCurve();

        [Header("猛拽冲击顿挫与广角 FOV 爆开")]
        [Tooltip("切场瞬间被猛拽时的俯仰冲击顿挫（度；正=瞬间下压再回抬，负=瞬间猛仰再回正，模拟真实甩镜惯性）")]
        [Range(-20f, 20f)] public float whipPitchKick = 6.0f;
        [Tooltip("切场瞬间被猛拽时的轻微侧倾甩头（度；临界阻尼快速回正，消除机器滑轨感）")]
        [Range(-15f, 15f)] public float whipRollKick = 2.2f;
        [Tooltip("切场瞬间猛拽冲量的达峰时间（秒；越小抽拽越狠，推荐 0.05~0.11s）")]
        [Range(0.03f, 0.30f)] public float whipImpulsePeakSec = 0.075f;
        [Tooltip("勾选：起始 FOV 自动承接切场前一帧的 FOV；取消：使用下方手动起始 FOV")]
        public bool inheritStartFov = true;
        [Range(20f, 125f)] public float startFov = 72f;
        [Tooltip("过渡到的目标广角 FOV（度；推荐 85°~95°）")]
        [Range(20f, 135f)] public float targetFov = 90f;
        [Tooltip("切场猛拽瞬间广角冲过头的额外过冲幅度（度；如目标 90° + 过冲 8° → 瞬间炸到 98° 再呼吸回稳到 90°）")]
        [Range(-10f, 25f)] public float fovOvershoot = 8.0f;
        [Tooltip("广角 FOV 过渡曲线（0=起始 FOV，1=目标广角 FOV）")]
        public AnimationCurve fovCurve = CreateWhipYankFovCurve();
        [Tooltip("切场后叠加『环境颠簸震荡』的强度倍率（0=纯干净平滑轨迹，1=保留完整震荡）")]
        [Range(0f, 1.5f)] public float swayMultiplier = 0.35f;

        public static AnimationCurve CreateWhipYankMotionCurve()
        {
            // 瞬间暴拽甩出(前7%时间轰出54%、前18%甩出80.5%) -> 强惯性漂移缓停(余段严格单调丝滑减速)
            return new AnimationCurve(
                new Keyframe(0.00f, 0.000f, 0f, 10.50f),
                new Keyframe(0.07f, 0.540f, 4.20f, 4.20f),
                new Keyframe(0.18f, 0.805f, 1.45f, 1.45f),
                new Keyframe(0.45f, 0.942f, 0.28f, 0.28f),
                new Keyframe(1.00f, 1.000f, 0.04f, 0f)
            );
        }

        public static AnimationCurve CreateWhipYankFovCurve()
        {
            // 切场瞬间急速炸开广角，配合 fovOvershoot 制造强烈推背抽拽感
            return new AnimationCurve(
                new Keyframe(0.00f, 0.000f, 0f, 11.50f),
                new Keyframe(0.09f, 0.780f, 3.60f, 3.60f),
                new Keyframe(0.24f, 0.960f, 0.55f, 0.55f),
                new Keyframe(1.00f, 1.000f, 0f, 0f)
            );
        }

        public static AnimationCurve CreateDefaultMotionCurve()
        {
            return CreateWhipYankMotionCurve();
        }

        public static AnimationCurve CreateDefaultFovCurve()
        {
            return CreateWhipYankFovCurve();
        }

        public static AnimationCurve CreateSmoothMotionCurve()
        {
            return new AnimationCurve(
                new Keyframe(0.00f, 0.000f, 0f, 2.35f),
                new Keyframe(0.32f, 0.560f, 1.25f, 1.25f),
                new Keyframe(0.68f, 0.885f, 0.58f, 0.58f),
                new Keyframe(1.00f, 1.000f, 0.08f, 0f)
            );
        }

        public static AnimationCurve CreateSmoothFovCurve()
        {
            return new AnimationCurve(
                new Keyframe(0.00f, 0.000f, 0f, 2.20f),
                new Keyframe(0.45f, 0.720f, 0.95f, 0.95f),
                new Keyframe(1.00f, 1.000f, 0f, 0f)
            );
        }

        public void ApplyWhipYankPreset(float defaultStart = 3.05f, float defaultEnd = 5.07f)
        {
            enabled = true;
            startTime = defaultStart;
            endTime = Mathf.Max(defaultStart + 0.1f, defaultEnd);
            previewInEditMode = true;
            holdAtEnd = true;
            drawSceneArcGizmo = true;
            inheritRecoilStartPosition = true;
            startOffset = Vector3.zero;
            lockEndPose = false;
            cutPitchDegrees = -16f;
            endPitchDegrees = -18f;
            yawOffsetDegrees = 0f;
            rollDegrees = 0f;
            pullbackDistance = 36f;
            dropHeight = 24f;
            lateralOffset = 0f;
            arcDropBias = 0.88f;
            arcKneePosition = 0.22f;
            lateralArcBulge = 0f;
            motionCurve = CreateWhipYankMotionCurve();
            whipPitchKick = 6.0f;
            whipRollKick = 2.2f;
            whipImpulsePeakSec = 0.075f;
            inheritStartFov = true;
            startFov = 72f;
            targetFov = 90f;
            fovOvershoot = 8.0f;
            fovCurve = CreateWhipYankFovCurve();
            swayMultiplier = 0.35f;
        }

        public void ApplySmoothPreset()
        {
            lockEndPose = false;
            pullbackDistance = 24f;
            dropHeight = 10f;
            arcDropBias = 0.72f;
            arcKneePosition = 0.30f;
            motionCurve = CreateSmoothMotionCurve();
            whipPitchKick = 0f;
            whipRollKick = 0f;
            fovOvershoot = 0f;
            fovCurve = CreateSmoothFovCurve();
        }

        public void ResetToDefault(float defaultStart = 3.05f, float defaultEnd = 5.07f)
        {
            ApplyWhipYankPreset(defaultStart, defaultEnd);
        }
    }
}
