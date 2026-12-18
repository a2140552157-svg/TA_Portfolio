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
    public sealed class GiantMeteorTrack
    {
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
