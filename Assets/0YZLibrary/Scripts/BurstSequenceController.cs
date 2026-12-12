using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
#endif

/// <summary>
/// 星铁爆发特效连贯动作总控脚本：
/// - 编辑模式：使用临时 MaterialPropertyBlock 实时预览/拖进度条/慢放，零污染 .mat 资产；
/// - 运行模式：为每层克隆独立运行时 Material 并在 OnDestroy 自动销毁，100% 保持 URP SRP Batcher 合批；
/// - 支持无缝对接 Unity Timeline / Animation（只需对 currentTime K 帧即可）。
/// </summary>
[ExecuteAlways]
[DisallowMultipleComponent]
public sealed class BurstSequenceController : MonoBehaviour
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
        [Tooltip("广角冲击后的呼吸回弹比例（0=与机身同向滑行不抵消后退感；有复杂3D前景时可调高出 Dolly-Zoom 呼吸感）")]
        [Range(0f, 1f)] public float fovReturnDecay = 0.0f;
        [Tooltip("起爆瞬间镜头受冲击微微上扬的最大仰角（度；按临界阻尼平滑回正，彻底消除平移滑轨的僵硬感）")]
        [Range(-8f, 8f)] public float pitchKick = 2.6f;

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
        public RainLayer near, mid, far, ultra;
        public int ultraSeed;
        public float ultraLeft, ultraRight, ultraSpacing, ultraTilt;
        public float ultraJitter, ultraSpeed;
        public int seed;
        public float halfWidth, maxTilt, foregroundScale, heightJitter;
        public Vector2 lead, initialSpeed, sizeRange;
        public float brightness, smokeWidth, smokeLifetime;
        public float scatter, fireDuration;
        public Vector2 nearXZJitter;
        public bool hasNearXZJitter;
        public bool simpleMidRain;
        public int closeCount;
        public float closeRatio;
        public bool fragments;
        public float fragmentLife, fragmentSpeed, fragmentNoise, fragmentTrail;
        public int Total => near.count + mid.count + far.count + ultra.count;

        public static Stage2RainSettings Default => new Stage2RainSettings
        {
            ultra = new RainLayer(3,new Vector2(5.5f,8.5f),0.88f,0.16f,1f,3.6f,1.23f),
            ultraSeed = 42, ultraLeft = 0.28f, ultraRight = 0.71f, ultraSpacing = 0.16f,
            ultraTilt = 13f, ultraJitter = 0.09f, ultraSpeed = 0.8f,
            near = new RainLayer(9,new Vector2(150f,220f),0.70f,0.39f,0.72f,2.8f,1f),
            mid = new RainLayer(18,new Vector2(250f,400f),0.67f,0.42f,0.63f,1.65f,2.2f),
            far = new RainLayer(36,new Vector2(450f,700f),0.65f,0.46f,0.54f,1.1f,4.5f),
            closeCount = 3, closeRatio = 0.65f,
            nearXZJitter = new Vector2(0.18f,0.27f), hasNearXZJitter = true,
            seed = 42, halfWidth = 0.588f, maxTilt = 28f, foregroundScale = 0.2f, heightJitter = 1f,
            lead = new Vector2(0.38f,0.62f), initialSpeed = new Vector2(0.78f,0.98f), sizeRange = new Vector2(0.82f,1.18f),
            brightness = 1f, smokeWidth = 0.46f, smokeLifetime = 1.35f, scatter = 0.8f, fireDuration = 1.55f,
            fragments = true, fragmentLife = 0.65f, fragmentSpeed = 1f, fragmentNoise = 1f, fragmentTrail = 0.35f
        };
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
        [Tooltip("第二镜沿用当前 YHSmoke 模板，分别在近中远三个深度落下。")]
        public bool rainAfterCut;
        [HideInInspector] public int rainCountPerLayer = 10; // 兼容旧场景密度
        [SerializeField, HideInInspector] private Stage2RainSettings rainSettings;
        public Stage2RainSettings Rain
        {
            get
            {
                if (rainSettings.foregroundScale > 0f)
                {
                    var saved = rainSettings;
                    if (saved.ultra.depth.y <= 0f) // 旧场景仅补齐新层，数量为零仍然有效
                    {
                        var defaultsUltra = Stage2RainSettings.Default;
                        saved.ultra = defaultsUltra.ultra;
                        saved.ultraSeed = defaultsUltra.ultraSeed;
                        saved.ultraLeft = defaultsUltra.ultraLeft;
                        saved.ultraRight = defaultsUltra.ultraRight;
                        saved.ultraSpacing = defaultsUltra.ultraSpacing;
                        saved.ultraTilt = defaultsUltra.ultraTilt;
                        saved.ultraJitter = defaultsUltra.ultraJitter;
                        saved.ultraSpeed = defaultsUltra.ultraSpeed;
                    }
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
        [Tooltip("保留旧场景引用，第二镜使用空中轨迹。")]
        public Transform rainGround;
        [Tooltip("第二镜复用的粒子子物体。模板已有该物体时直接使用克隆中的对应子物体。")]
        public Transform rainSmokeSource;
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

    [Header("Playback Controls")]
    [Min(0.2f)]
    public float totalDuration = 2.4f;

    [Tooltip("当前播放时间（秒）。Timeline / Animation 直接 K 此属性即可驱动整套连贯动作")]
    public float currentTime = 0f;

    [Range(0.01f, 5.0f)]
    public float playbackSpeed = 1.0f;

    public bool playOnEnable = true;
    public bool loop = true;
#if UNITY_EDITOR
    [HideInInspector] public bool previewLoopRange;
    [HideInInspector] public Vector2 previewRange;
    public const float MinPreviewSpan = 0.05f;
    public Vector2 PreviewBounds
    {
        get
        {
            float start = Mathf.Clamp(previewRange.x,0f,totalDuration - MinPreviewSpan);
            float end = previewRange.y > 0f ? Mathf.Min(previewRange.y,totalDuration) : totalDuration;
            return new Vector2(start,Mathf.Max(start + MinPreviewSpan,end));
        }
    }
#endif
    private float PlaybackStart
    {
        get
        {
#if UNITY_EDITOR
            if (previewLoopRange) return PreviewBounds.x;
#endif
            return 0f;
        }
    }

    [Tooltip("非循环单次播放到达总时长结束时，自动隐藏全部特效层与后处理（避免在截断帧定格）")]
    public bool hideOnComplete = false;

    [Tooltip("阶段一硬切清场秒数（<=0不启用）：所有早于此时间启动的前段轨道一到此秒数立刻嘎巴隐藏，绝不改变它们原速度；从此时刻起的新轨道无缝接棒")]
    [Min(0f)]
    public float stageCutTime = 0f;

    [Tooltip("编辑模式下勾选后可在 Inspector 里直接播放或拖动 Current Time 实时预览")]
    public bool previewInEditMode = true;

    [Header("Choreographed Tracks")]
    public List<LayerTrack> tracks = new List<LayerTrack>();

    [Header("Space Collapse Post-Process (URP Stage-1 Implosion)")]
    public SpaceCollapsePostTrack spaceCollapsePost = new SpaceCollapsePostTrack();

    [Header("Impact Frame Post-Process (URP)")]
    public ImpactPostTrack impactPost = new ImpactPostTrack();

    [Header("Black Hole Camera Post-Process (URP)")]
    public BlackHolePostTrack blackHolePost = new BlackHolePostTrack();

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

        [Header("切场硬切机位（从看顶空硬切为稍微仰视）")]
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
        [Tooltip("勾选：起始 FOV 自动承接切场前一帧的 FOV（如震退后的 72°）；取消：使用下方手动起始 FOV")]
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

    [Header("Post-Explosion 3D Camera Recoil")]
    public CameraRecoilTrack cameraRecoil = new CameraRecoilTrack();

    [Header("Post-Explosion Bumpy Road Camera Sway")]
    public CameraBumpySwayTrack cameraBumpySway = new CameraBumpySwayTrack();

    [Header("Meteor Cut Camera Arc Pullback (Stage-2 Camera)")]
    public CameraCutPullbackTrack cameraCutPullback = new CameraCutPullbackTrack();

    [Header("Cloud Eye Breach & Meteor Emergence")]
    public MeteorEmergenceTrack meteorEmergence = new MeteorEmergenceTrack();

    [Header("YHSmoke Meteor Plunge Track")]
    public YHSmokeTrack yhSmokeTrack = new YHSmokeTrack();

    [Header("YHSmoke Companion Meteor Swarm Track")]
    public MeteorSwarmTrack meteorSwarm = new MeteorSwarmTrack();

    [Header("Post-Explosion Screen-Space Giant Meteor")]
    public GiantMeteorTrack giantMeteor = new GiantMeteorTrack();

    [Header("Meteor Descent Post-Process (URP Reuse Pass 1)")]
    public MeteorDescentPostTrack meteorDescentPost = new MeteorDescentPostTrack();
    public MeteorDescentPostTrack giantMeteorDescentPost = new MeteorDescentPostTrack { enabled = false, startTime = 3.06f, endTime = 4.79f };

    // Shader Property IDs（零字符串 GC；各 Shader 已移除多余自播/循环开关，单轨每帧仅写入 1 个浮点进度）
    private static readonly int IdProgress = Shader.PropertyToID("_Progress");
    private static readonly int IdBurstProgress = Shader.PropertyToID("_BurstProgress");
    private static readonly int IdCharge = Shader.PropertyToID("_Charge");
    private static readonly int IdEndFadeOut = Shader.PropertyToID("_EndFadeOut");
    private static readonly int IdTimelineFade = Shader.PropertyToID("_TimelineFade");

    // 运行时克隆材质缓存（100% SRP Batcher 友好，不打断合批；并行数组实现 O(1) 零哈希读取 + 脏值去重）
    private readonly Dictionary<Renderer, Material> runtimeMaterials = new Dictionary<Renderer, Material>();
    private readonly Dictionary<Renderer, Material> originalSharedMaterials = new Dictionary<Renderer, Material>();
    private Renderer[] cachedRenderers;
    private Material[] trackRuntimeMats;
    private float[] cachedTrackValue;
    private float[] cachedEndFadeOut;

    // 编辑模式临时 MPB（不改脏 .mat 文件）
    private MaterialPropertyBlock editMpb;

    // 3D 相机震退无损增量追踪（仅记录与抵消本脚本施加的增量，绝不漂移或覆盖场景相机原位）
    private Camera appliedCamRef;
    private Camera cachedFallbackCam;
    private Vector3 appliedCamPosDelta;
    private Quaternion appliedCamRotDelta = Quaternion.identity;
    private float appliedCamFovDelta;
    private bool hasAppliedCameraRecoil;

    private bool isPlayingRuntime;
    private bool spaceCollapsePostActive;
    private bool impactPostActive;
    private bool blackHolePostActive;
    private bool meteorDescentPostActive;
    private bool cloudEyePulseActive;
    private float lastEvaluatedTime = float.NaN;

    // 陨石破云无损快照与运行时粒子周期追踪（确保编辑模式/保存/切 Play 时 100% 归位）
    private bool hasAppliedMeteorState;
    private Transform appliedMeteorRoot;
    private Transform cachedFallbackMeteorRoot;
    private bool searchedFallbackMeteorRoot;
    private Vector3 savedMeteorPos;
    private Quaternion savedMeteorRot = Quaternion.identity;
    private Vector3 savedMeteorScale = Vector3.one;
    private bool savedMeteorActive;
    private Transform appliedRockVisual;
    private Quaternion savedRockLocalRot = Quaternion.identity;
    private ParticleSystem[] cachedMeteorParticles;
    private MeteorBowShock cachedMainBowShock;
    private MeteorSecondaryFragments cachedMainFragments;
    private bool meteorWasVisibleInPlay;
    private float lastMeteorAgeInPlay = -1f;

    private sealed class SwarmSlot
    {
        public Transform root;
        public Transform rockVisual;
        public Quaternion savedRockLocalRot = Quaternion.identity;
        public Vector3 baseScale = Vector3.one;
        public ParticleSystem[] particles;
        public ParticleSystem rainSmoke;
        public ParticleSystem.Particle[] rainPreviewParticles;
        public float rainSmokeDistanceRate, rainSmokeSize, rainSmokeLife;
        public bool particlesRefreshedAfterEnable;
        public MeteorBowShock bowShock;
        public MeteorSecondaryFragments fragments;
        public bool wasVisibleInPlay;
        public float lastAgeInPlay = -1f;
        public float rainStartTime, rainEndTime, rainInitialSpeed;
        public Vector3 rainFrom, rainTo;
    }

    private GameObject swarmPoolRoot;
    private bool stage2RainPrepared;
    private Transform rainForeground, rainClose, rainMid, rainFar;
    private Transform rainUltra, rainUltraCamera;
    private const float UltraScale = 0.05f;
    private readonly Dictionary<Material,Material> rainSmokeMaterials = new Dictionary<Material,Material>();
    private static readonly int FireAgeScaleId = Shader.PropertyToID("_FireAgeScale");
    private int rainPoolNear, rainPoolMid, rainPoolUltra;
    private Transform rainPoolSmokeSource;
    public void RefreshStage2Rain() => stage2RainPrepared = false;
    private Vector3 rainCameraStart, rainCameraControl, rainCameraEnd;
    private int rainPoolFirstSlot, rainPoolCount, preparedRainSeed;
    private Transform swarmPoolTemplateRef;
    private readonly List<SwarmSlot> swarmSlots = new List<SwarmSlot>();
    private SwarmLodStats lastSwarmLodStats;
    public SwarmLodStats LastSwarmLodStats => lastSwarmLodStats;

    private CloudEyeScreenSpaceMeteor appliedGiantMeteor;
    private CloudEyeScreenSpaceMeteor cachedFallbackGiantMeteor;
    private bool searchedFallbackGiantMeteor;
#if UNITY_EDITOR
    private bool isPlayingInEditor;
    private double lastEditorTime;
#endif

    private void Reset()
    {
        BuildDefaultTracks();
        AutoBindChildren();
    }

    private void OnEnable()
    {
        searchedFallbackMeteorRoot = false;
        cachedFallbackMeteorRoot = null;
        searchedFallbackGiantMeteor = false;
        cachedFallbackGiantMeteor = null;

        if (tracks == null || tracks.Count == 0)
        {
            BuildDefaultTracks();
            AutoBindChildren();
        }

#if UNITY_EDITOR
        RegisterEditorCameraSafetyCallbacks();
#endif

        if (Application.isPlaying)
        {
            ClearEditModeBlocks();
            PrepareRuntimeMaterials();
            if (yhSmokeTrack != null)
            {
                YHSmokeFallUI.SetGlobalVisible(!yhSmokeTrack.hideSmokeFallUI);
            }
            else if (meteorEmergence != null)
            {
                YHSmokeFallUI.SetGlobalVisible(!meteorEmergence.hideSmokeFallUI);
            }
            isPlayingRuntime = playOnEnable;
            if (playOnEnable) currentTime = PlaybackStart;
            if (meteorSwarm != null && meteorSwarm.enabled && GetStage2RainCount() > 0)
            {
                Transform template = ResolveSwarmTemplate();
                if (template != null) EnsureLayeredSwarmPool(template,Mathf.Clamp(meteorSwarm.meteorCount,1,24),GetStage2RainCount());
            }
            lastEvaluatedTime = float.NaN;
            Evaluate(currentTime);
        }
        else
        {
#if UNITY_EDITOR
            EditorApplication.update -= EditorTick;
            EditorApplication.update += EditorTick;
            lastEditorTime = EditorApplication.timeSinceStartup;
            if (previewInEditMode)
            {
                lastEvaluatedTime = float.NaN;
                Evaluate(currentTime);
            }
#endif
        }
    }

    private void OnDisable()
    {
        ClearImpactPostIfActive();
#if UNITY_EDITOR
        isPlayingInEditor = false;
        EditorApplication.update -= EditorTick;
        UnregisterEditorCameraSafetyCallbacks();
#endif
        if (!Application.isPlaying)
        {
            ClearEditModeBlocks();
            RestoreAllRenderersVisible();
        }
    }

    private void OnDestroy()
    {
        ClearImpactPostIfActive();
#if UNITY_EDITOR
        UnregisterEditorCameraSafetyCallbacks();
#endif
        CleanupRuntimeMaterials();
    }

    private void OnValidate()
    {
        RefreshStage2Rain();
        totalDuration = Mathf.Max(totalDuration, 0.2f);
        currentTime = Mathf.Clamp(currentTime, 0f, totalDuration);
        lastEvaluatedTime = float.NaN;
        InvalidateCachedTrackValues();

        if (!isActiveAndEnabled) return;

        if (Application.isPlaying)
        {
            if (yhSmokeTrack != null)
            {
                YHSmokeFallUI.SetGlobalVisible(!yhSmokeTrack.hideSmokeFallUI);
            }
            else if (meteorEmergence != null)
            {
                YHSmokeFallUI.SetGlobalVisible(!meteorEmergence.hideSmokeFallUI);
            }
            Evaluate(currentTime);
        }
        else
        {
            if (previewInEditMode) Evaluate(currentTime);
            else
            {
                ClearImpactPostIfActive();
                ClearEditModeBlocks();
                RestoreAllRenderersVisible();
            }
        }
    }

    private void Update()
    {
        if (!Application.isPlaying) return;

        if (isPlayingRuntime)
        {
            AdvanceTime(Time.deltaTime * playbackSpeed);
            Evaluate(currentTime);
        }
    }

    private void LateUpdate()
    {
        // 支持 Timeline / Animation 在外部直接驱动 currentTime（仅当时间变化时刷新，避免暂停/结束后每帧重复提交）
        if (Application.isPlaying && !isPlayingRuntime && !Mathf.Approximately(currentTime, lastEvaluatedTime))
        {
            Evaluate(currentTime);
        }
    }

    public void Play()
    {
#if UNITY_EDITOR
        if (previewLoopRange)
        {
            Vector2 range = PreviewBounds;
            if (currentTime < range.x || currentTime >= range.y) currentTime = range.x;
        }
#endif
        if (Application.isPlaying)
        {
            isPlayingRuntime = true;
        }
#if UNITY_EDITOR
        else
        {
            previewInEditMode = true;
            isPlayingInEditor = true;
            lastEditorTime = EditorApplication.timeSinceStartup;
        }
#endif
    }

    public void Pause()
    {
        if (Application.isPlaying) isPlayingRuntime = false;
#if UNITY_EDITOR
        else isPlayingInEditor = false;
#endif
    }

    public void Replay()
    {
        currentTime = PlaybackStart;
        Play();
        Evaluate(currentTime);
    }

    public void SetNormalizedTime(float normalized01)
    {
        currentTime = Mathf.Clamp01(normalized01) * totalDuration;
        Evaluate(currentTime);
    }

    public bool IsPlayingNow
    {
        get
        {
            if (Application.isPlaying) return isPlayingRuntime;
#if UNITY_EDITOR
            return isPlayingInEditor;
#else
            return false;
#endif
        }
    }

    private void AdvanceTime(float dt)
    {
#if UNITY_EDITOR
        if (previewLoopRange)
        {
            Vector2 range = PreviewBounds;
            if (currentTime < range.x || currentTime >= range.y) currentTime = range.x;
            currentTime += dt;
            if (currentTime >= range.y) currentTime = range.x + (currentTime - range.x) % (range.y - range.x);
            return;
        }
#endif
        currentTime += dt;
        if (currentTime > totalDuration)
        {
            if (loop)
            {
                currentTime %= totalDuration;
            }
            else
            {
                currentTime = totalDuration;
                Pause();
            }
        }
    }

    public void Evaluate(float timeSec)
    {
        if (tracks == null) return;
        lastEvaluatedTime = timeSec;

        int trackCount = tracks.Count;
        bool hideAllFinished = hideOnComplete && !loop && timeSec >= totalDuration - 0.0001f;
        if (hideAllFinished)
        {
            for (int i = 0; i < trackCount; i++)
            {
                var r = tracks[i]?.targetRenderer;
                if (r != null && r.enabled) r.enabled = false;
            }
            ClearImpactPostIfActive();
            if (yhSmokeTrack != null && yhSmokeTrack.enabled && yhSmokeTrack.hideOutsideWindow)
            {
                Transform smokeRoot = ResolveYHSmokeRoot();
                if (smokeRoot != null)
                {
                    EnsureYHSmokeSnapshot(smokeRoot, ResolveYHSmokeRock(smokeRoot));
                    if (smokeRoot.gameObject.activeSelf)
                    {
                        smokeRoot.gameObject.SetActive(false);
                    }
                }
            }
            if (giantMeteor != null && giantMeteor.enabled && giantMeteor.hideOutsideWindow)
            {
                CloudEyeScreenSpaceMeteor gm = ResolveGiantMeteor();
                if (gm != null)
                {
                    appliedGiantMeteor = gm;
                    gm.SetTimelineControl(this, new CloudEyeScreenSpaceMeteor.TimelineControlState
                    {
                        active = true,
                        visible = false,
                        screenRatioMultiplier = 1f,
                        viewportOffsetDelta = Vector2.zero
                    });
                }
            }
            return;
        }

        bool useRuntimeMat = Application.isPlaying;
        if (useRuntimeMat)
        {
            if (trackRuntimeMats == null || trackRuntimeMats.Length != trackCount)
            {
                PrepareRuntimeMaterials();
            }
        }
        else if (editMpb == null)
        {
            editMpb = new MaterialPropertyBlock();
        }

        bool hasStageCut = stageCutTime > 0.001f;
        float cutThreshold = stageCutTime - 0.0001f;

        for (int i = 0; i < trackCount; i++)
        {
            LayerTrack track = tracks[i];
            if (track == null || track.targetRenderer == null) continue;

            if (!track.enabled)
            {
                if (track.targetRenderer.enabled) track.targetRenderer.enabled = false;
                continue;
            }

            bool hardCutOut = hasStageCut && track.startTime < cutThreshold && timeSec >= stageCutTime;
            bool inWindow = !hardCutOut && timeSec >= track.startTime && timeSec <= track.endTime;

            if (track.hideOutsideWindow)
            {
                if (track.targetRenderer.enabled != inWindow)
                {
                    track.targetRenderer.enabled = inWindow;
                }
                if (!inWindow) continue;
            }
            else if (!track.targetRenderer.enabled)
            {
                track.targetRenderer.enabled = true;
            }

            float span = Mathf.Max(track.endTime - track.startTime, 0.0001f);
            float u = Mathf.Clamp01((timeSec - track.startTime) / span);
            float val = track.valueCurve != null ? track.valueCurve.Evaluate(u) : u;

            if (useRuntimeMat)
            {
                Material mat = ReferenceEquals(cachedRenderers[i], track.targetRenderer)
                    ? trackRuntimeMats[i]
                    : CacheTrackRuntimeMaterial(i, track.targetRenderer);
                if (mat == null) continue;
                ApplyTrackToMaterial(mat, track, val, ref cachedTrackValue[i], ref cachedEndFadeOut[i]);
            }
            else
            {
                editMpb.Clear();
                ApplyTrackToBlock(editMpb, track, val);
                track.targetRenderer.SetPropertyBlock(editMpb);
            }
        }

        EvaluateSpaceCollapsePost(timeSec);
        EvaluateImpactPost(timeSec);
        EvaluateBlackHolePost(timeSec);
        // 先无损归位相机再刷新云洞破开与 YHSmoke（基于震退定格后的固定视锥走严格 3D 直线，绝不拐弯），最后施加相机震退/震荡
        RestoreCameraRecoil();
        EvaluateMeteorEmergence(timeSec);
        EvaluateYHSmoke(timeSec);
        EvaluateMeteorSwarm(timeSec);
        bool useGiantMeteorPost = IsMeteorPostInWindow(giantMeteorDescentPost, timeSec);
        if (!useGiantMeteorPost)
        {
            if (IsMeteorPostInWindow(meteorDescentPost, timeSec)) EvaluateMeteorDescentPost(timeSec, meteorDescentPost, false);
            else ClearOnlyMeteorDescentPost();
        }
        EvaluateCameraRecoil(timeSec);
        // 屏幕空间巨型陨石在相机震退之后刷新，确保震退/FOV变化时依旧 0 延迟死锁云洞正中
        EvaluateGiantMeteor(timeSec);
        if (useGiantMeteorPost) EvaluateMeteorDescentPost(timeSec, giantMeteorDescentPost, true); // 先更新巨型陨石位置，再取后处理中心。
    }

    private void ClearImpactPostIfActive()
    {
        if (spaceCollapsePostActive)
        {
            spaceCollapsePostActive = false;
            BurstImpactOverrideState.ClearSpaceCollapse(this);
        }
        if (impactPostActive)
        {
            impactPostActive = false;
            BurstImpactOverrideState.Clear(this);
        }
        if (blackHolePostActive)
        {
            blackHolePostActive = false;
            BurstImpactOverrideState.ClearBlackHole(this);
        }
        if (meteorDescentPostActive)
        {
            meteorDescentPostActive = false;
            BurstImpactOverrideState.ClearMeteorPost(this);
        }
        RestoreGiantMeteor();
        RestoreMeteorSwarm();
        RestoreYHSmoke();
        RestoreMeteorEmergence();
        RestoreCameraRecoil();
    }

    private void ClearOnlySpaceCollapsePost()
    {
        if (spaceCollapsePostActive)
        {
            spaceCollapsePostActive = false;
            BurstImpactOverrideState.ClearSpaceCollapse(this);
        }
    }

    private void EvaluateSpaceCollapsePost(float timeSec)
    {
        if (spaceCollapsePost == null || !spaceCollapsePost.enabled
            || timeSec < spaceCollapsePost.startTime || timeSec > spaceCollapsePost.endTime)
        {
            ClearOnlySpaceCollapsePost();
            return;
        }

        float span = Mathf.Max(spaceCollapsePost.endTime - spaceCollapsePost.startTime, 0.0001f);
        float u = Mathf.Clamp01((timeSec - spaceCollapsePost.startTime) / span);
        float masterInt = spaceCollapsePost.intensityCurve != null
            ? Mathf.Clamp01(spaceCollapsePost.intensityCurve.Evaluate(u))
            : 1f;

        if (masterInt <= 0.001f)
        {
            ClearOnlySpaceCollapsePost();
            return;
        }

        spaceCollapsePostActive = true;
        BurstImpactOverrideState.SetSpaceCollapse(this, new BurstImpactOverrideState.SpaceCollapseSettings
        {
            active = true,
            masterIntensity = masterInt,
            timelineTime = timeSec,
            useWorldOrigin = spaceCollapsePost.followControllerCenter,
            worldOrigin = spaceCollapsePost.followControllerCenter ? transform.position : Vector3.zero,
            fallbackCenterUV = new Vector2(0.5f, 0.5f),
            pullStrength = spaceCollapsePost.pullStrength,
            collapseRadius = spaceCollapsePost.collapseRadius,
            swirlStrength = spaceCollapsePost.swirlStrength,
            rippleAmplitude = spaceCollapsePost.rippleAmplitude,
            rippleFrequency = spaceCollapsePost.rippleFrequency,
            rippleSpeed = spaceCollapsePost.rippleSpeed,
            stretchBlurStrength = spaceCollapsePost.stretchBlurStrength,
            chromaticSplit = spaceCollapsePost.chromaticSplit,
            instabilityFlicker = spaceCollapsePost.instabilityFlicker,
            shakeAmplitude = spaceCollapsePost.shakeAmplitude,
            shakeFrequency = spaceCollapsePost.shakeFrequency,
            vignetteStrength = spaceCollapsePost.vignetteStrength,
            vignetteTint = spaceCollapsePost.vignetteTint
        });
    }

    private void ClearOnlyImpactPost()
    {
        if (impactPostActive)
        {
            impactPostActive = false;
            BurstImpactOverrideState.Clear(this);
        }
    }

    private void ClearOnlyBlackHolePost()
    {
        if (blackHolePostActive)
        {
            blackHolePostActive = false;
            BurstImpactOverrideState.ClearBlackHole(this);
        }
    }

    private void ClearOnlyMeteorDescentPost()
    {
        if (meteorDescentPostActive)
        {
            meteorDescentPostActive = false;
            BurstImpactOverrideState.ClearMeteorPost(this);
        }
    }

    private bool IsMeteorPostInWindow(MeteorDescentPostTrack post, float timeSec)
    {
        return post != null && post.enabled && timeSec >= post.startTime && timeSec <= post.endTime
            && (Application.isPlaying || (previewInEditMode && post.previewInEditMode));
    }

    private void EvaluateMeteorDescentPost(float timeSec, MeteorDescentPostTrack post, bool followGiantMeteor)
    {
        float span = Mathf.Max(post.endTime - post.startTime, 0.0001f);
        float u = Mathf.Clamp01((timeSec - post.startTime) / span);
        float masterInt = (post.intensityCurve != null && post.intensityCurve.length > 0)
            ? Mathf.Clamp01(post.intensityCurve.Evaluate(u))
            : 1f;
        float scorchInt = (post.scorchCurve != null && post.scorchCurve.length > 0)
            ? Mathf.Clamp01(post.scorchCurve.Evaluate(u))
            : masterInt;

        if (masterInt <= 0.001f && scorchInt <= 0.001f)
        {
            ClearOnlyMeteorDescentPost();
            return;
        }

        Vector3 worldOrigin = Vector3.zero;
        bool trackWorld = false;
        if (post.followMeteorCenter)
        {
            if (followGiantMeteor)
            {
                trackWorld = appliedGiantMeteor != null && appliedGiantMeteor.TryGetTimelineWorldCenter(out worldOrigin);
            }
            else
            {
                Transform smokeRoot = ResolveYHSmokeRoot();
                trackWorld = smokeRoot != null && smokeRoot.gameObject.activeInHierarchy;
                if (trackWorld) worldOrigin = smokeRoot.position;
            }
        }

        meteorDescentPostActive = true;
        BurstImpactOverrideState.SetMeteorPost(this, new BurstImpactOverrideState.BlackHoleSettings
        {
            active = true,
            masterIntensity = masterInt,
            warmSurgeIntensity = scorchInt,
            normalizedTime = u,
            timelineTime = timeSec,
            useWorldOrigin = trackWorld,
            worldOrigin = worldOrigin,
            fallbackCenterUV = new Vector2(0.5f, 0.5f),
            radialBlurStrength = post.radialBlurStrength,
            chromaticSplit = post.chromaticSplit,
            innerProtectRadius = post.innerProtectRadius,
            innerProtectSoftness = post.innerProtectSoftness,
            vignetteStrength = post.vignetteStrength,
            vignetteStart = post.vignetteStart,
            vignetteSoftness = post.vignetteSoftness,
            vignetteColor = post.vignetteColor,
            exposureBoost = post.exposureBoost,
            warmWashIntensity = post.warmWashIntensity,
            coreGlowBoost = post.coreGlowBoost,
            warmWashColor = post.warmWashColor,
            shakeAmplitude = 0f,
            shakeFrequency = 1f,
            shakeDecay = 1f,
            lensPunchStrength = 0f,
            radialTearStrength = 0f,
            heatHazeStrength = post.heatHazeStrength,
            heatWaveFrequency = post.heatWaveFrequency,
            heatWaveSpeed = post.heatWaveSpeed,
            heatLocalFocus = post.heatLocalFocus,
            contrastBoost = post.contrastBoost,
            anamorphicFlareStrength = post.anamorphicFlareStrength,
            filmGrainStrength = post.filmGrainStrength
        });
    }

    private void EvaluateImpactPost(float timeSec)
    {
        if (impactPost == null || !impactPost.enabled
            || timeSec < impactPost.startTime || timeSec > impactPost.endTime)
        {
            ClearOnlyImpactPost();
            return;
        }

        float span = Mathf.Max(impactPost.endTime - impactPost.startTime, 0.0001f);
        float u = Mathf.Clamp01((timeSec - impactPost.startTime) / span);
        float masterInt = impactPost.intensityCurve != null
            ? Mathf.Clamp01(impactPost.intensityCurve.Evaluate(u))
            : 1f;

        if (masterInt <= 0.001f)
        {
            ClearOnlyImpactPost();
            return;
        }

        float warpInt = impactPost.warpCurve != null
            ? Mathf.Clamp01(impactPost.warpCurve.Evaluate(u))
            : masterInt;

        impactPostActive = true;
        BurstImpactOverrideState.Set(this, new BurstImpactOverrideState.Settings
        {
            active = true,
            useVolumeStyle = impactPost.useVolumeStyle,
            masterIntensity = masterInt,
            warpIntensity = warpInt,
            useTimelineClock = true,
            timelineTime = timeSec,
            useWorldOrigin = impactPost.followControllerCenter,
            worldOrigin = impactPost.followControllerCenter ? transform.position : Vector3.zero,
            fallbackCenterUV = new Vector2(0.5f, 0.5f),
            scratchTexture = impactPost.scratchTexture,
            radialWarpStrength = impactPost.radialWarpStrength,
            beamEdgeJagged = impactPost.beamEdgeJagged,
            angularTiling = impactPost.angularTiling,
            radialTiling = impactPost.radialTiling,
            spikeSharpness = impactPost.spikeSharpness,
            planarDirectionalMix = impactPost.planarDirectionalMix,
            innerProtectRadius = impactPost.innerProtectRadius,
            innerProtectSoftness = impactPost.innerProtectSoftness,
            radialBlurStrength = impactPost.radialBlurStrength,
            flickerFPS = impactPost.flickerFPS,
            chromaticSplit = impactPost.chromaticSplit,
            desaturate = impactPost.desaturate,
            contrast = impactPost.contrast,
            contrastPivot = impactPost.contrastPivot,
            exposure = impactPost.exposure,
            invertFlash = impactPost.invertFlash,
            coreFlashBoost = impactPost.coreFlashBoost,
            tintColor = impactPost.tintColor
        });
    }

    private void EvaluateBlackHolePost(float timeSec)
    {
        if (blackHolePost == null || !blackHolePost.enabled
            || timeSec < blackHolePost.startTime || timeSec > blackHolePost.endTime)
        {
            ClearOnlyBlackHolePost();
            return;
        }

        float span = Mathf.Max(blackHolePost.endTime - blackHolePost.startTime, 0.0001f);
        float u = Mathf.Clamp01((timeSec - blackHolePost.startTime) / span);
        float masterInt = blackHolePost.intensityCurve != null
            ? Mathf.Clamp01(blackHolePost.intensityCurve.Evaluate(u))
            : 1f;
        float warmInt = blackHolePost.warmSurgeCurve != null
            ? Mathf.Clamp01(blackHolePost.warmSurgeCurve.Evaluate(u))
            : masterInt;

        if (masterInt <= 0.001f && warmInt <= 0.001f)
        {
            ClearOnlyBlackHolePost();
            return;
        }

        blackHolePostActive = true;
        BurstImpactOverrideState.SetBlackHole(this, new BurstImpactOverrideState.BlackHoleSettings
        {
            active = true,
            masterIntensity = masterInt,
            warmSurgeIntensity = warmInt,
            normalizedTime = u,
            timelineTime = timeSec,
            useWorldOrigin = blackHolePost.followControllerCenter,
            worldOrigin = blackHolePost.followControllerCenter ? transform.position : Vector3.zero,
            fallbackCenterUV = new Vector2(0.5f, 0.5f),
            radialBlurStrength = blackHolePost.radialBlurStrength,
            chromaticSplit = blackHolePost.chromaticSplit,
            innerProtectRadius = blackHolePost.innerProtectRadius,
            innerProtectSoftness = blackHolePost.innerProtectSoftness,
            vignetteStrength = blackHolePost.vignetteStrength,
            vignetteStart = blackHolePost.vignetteStart,
            vignetteSoftness = blackHolePost.vignetteSoftness,
            vignetteColor = blackHolePost.vignetteColor,
            exposureBoost = blackHolePost.exposureBoost,
            warmWashIntensity = blackHolePost.warmWashIntensity,
            coreGlowBoost = blackHolePost.coreGlowBoost,
            warmWashColor = blackHolePost.warmWashColor,
            shakeAmplitude = blackHolePost.shakeAmplitude,
            shakeFrequency = blackHolePost.shakeFrequency,
            shakeDecay = blackHolePost.shakeDecay,
            lensPunchStrength = blackHolePost.lensPunchStrength,
            tearScratchTexture = blackHolePost.tearScratchTexture != null
                ? blackHolePost.tearScratchTexture
                : (impactPost != null ? impactPost.scratchTexture : null),
            radialTearStrength = blackHolePost.radialTearStrength,
            tearAngularTiling = blackHolePost.tearAngularTiling,
            tearSharpness = blackHolePost.tearSharpness,
            tearFlickerFPS = blackHolePost.tearFlickerFPS
        });
    }

    public bool AlignBlackHolePostToVoidTrack()
    {
        if (blackHolePost == null) blackHolePost = new BlackHolePostTrack();
        if (tracks != null)
        {
            for (int i = 0; i < tracks.Count; i++)
            {
                if (tracks[i] != null && tracks[i].kind == LayerKind.BurstBlackVoidBlast)
                {
                    blackHolePost.startTime = tracks[i].startTime;
                    blackHolePost.endTime = tracks[i].endTime;
                    return true;
                }
            }
        }
        if (stageCutTime > 0.001f)
        {
            blackHolePost.startTime = stageCutTime;
            blackHolePost.endTime = Mathf.Max(totalDuration, stageCutTime + 0.52f);
            return true;
        }
        return false;
    }

    public bool AlignCameraRecoilToVoidTrack()
    {
        if (cameraRecoil == null) cameraRecoil = new CameraRecoilTrack();
        if (tracks != null)
        {
            for (int i = 0; i < tracks.Count; i++)
            {
                if (tracks[i] != null && tracks[i].kind == LayerKind.BurstBlackVoidBlast)
                {
                    cameraRecoil.startTime = tracks[i].startTime;
                    float tailEnd = tracks[i].endTime + 0.64f;
                    cameraRecoil.endTime = Mathf.Min(Mathf.Max(totalDuration, tracks[i].endTime), tailEnd);
                    return true;
                }
            }
        }
        if (stageCutTime > 0.001f)
        {
            cameraRecoil.startTime = stageCutTime;
            cameraRecoil.endTime = Mathf.Min(Mathf.Max(totalDuration, stageCutTime + 1.02f), stageCutTime + 1.02f);
            return true;
        }
        return false;
    }

    private Camera ResolveRecoilCamera()
    {
        if (cameraRecoil != null && cameraRecoil.targetCamera != null)
        {
            return cameraRecoil.targetCamera.cameraType == CameraType.Game ? cameraRecoil.targetCamera : null;
        }

        Camera mainCam = Camera.main;
        if (mainCam != null && mainCam.cameraType == CameraType.Game)
        {
            return mainCam;
        }

        if (cachedFallbackCam != null && cachedFallbackCam.isActiveAndEnabled && cachedFallbackCam.cameraType == CameraType.Game)
        {
            return cachedFallbackCam;
        }

        cachedFallbackCam = FindObjectOfType<Camera>();
        if (cachedFallbackCam != null && cachedFallbackCam.cameraType == CameraType.Game)
        {
            return cachedFallbackCam;
        }

        return null;
    }

    public void RestoreCameraRecoil()
    {
        if (!hasAppliedCameraRecoil) return;

        if (appliedCamRef != null)
        {
            Transform camTf = appliedCamRef.transform;
            camTf.position -= appliedCamPosDelta;
            if (appliedCamRotDelta != Quaternion.identity)
            {
                camTf.localRotation = Quaternion.Normalize(camTf.localRotation * Quaternion.Inverse(appliedCamRotDelta));
            }
            if (!appliedCamRef.orthographic)
            {
                appliedCamRef.fieldOfView -= appliedCamFovDelta;
            }
        }

        appliedCamRef = null;
        appliedCamPosDelta = Vector3.zero;
        appliedCamRotDelta = Quaternion.identity;
        appliedCamFovDelta = 0f;
        hasAppliedCameraRecoil = false;
    }

    private static float SampleBumpyAxis(float t, float swayFreq, float bumpFreq, float pothole, float seed)
    {
        // 1) 深沉大地低频震荡（气压与地震级重晃，沉稳有压迫感而非松散摇船）
        float seismicBase = (Mathf.PerlinNoise(t * swayFreq * 0.58f + seed, seed * 0.37f) - 0.5f) * 2f;
        float heavySway = (Mathf.PerlinNoise(t * swayFreq * 1.15f + seed * 1.73f, seed * 0.91f + 11.3f) - 0.5f) * 2f;
        // 2) 极端狂风/大气音爆中频拍击（约 6~9Hz，叠加气浪阵风包络，有紧绷冲击感而不发碎电钻颤）
        float gustEnvelope = Mathf.SmoothStep(0.28f, 0.85f, Mathf.PerlinNoise(t * swayFreq * 0.85f + seed * 0.63f, seed * 1.41f + 5.7f));
        float windBuffet = (Mathf.PerlinNoise(t * bumpFreq + seed * 2.41f, seed * 1.19f + 29.7f) - 0.5f) * 2f;
        // 3) 阵发性重气浪/冲击波拍击机身（急起沉落的非线性冲击脉冲）
        float shockRaw = Mathf.PerlinNoise(t * swayFreq * 1.65f + seed * 3.17f, seed * 0.77f + 47.2f);
        float shockPulse = 0f;
        if (shockRaw > 0.58f)
        {
            float k = (shockRaw - 0.58f) / 0.42f;
            shockPulse = k * k * 1.25f;
        }
        else if (shockRaw < 0.42f)
        {
            float k = (0.42f - shockRaw) / 0.42f;
            shockPulse = -k * k * 1.25f;
        }
        return seismicBase * 0.52f + heavySway * 0.44f + (windBuffet * (0.28f + 0.42f * gustEnvelope) + shockPulse * 0.55f) * pothole;
    }

    public bool TryGetCutPullbackControlPoints(
        out Camera resolvedCam,
        out Vector3 p0,
        out Vector3 p1,
        out Vector3 p2,
        out Quaternion startRot,
        out Quaternion endRot,
        out float resolvedStartFov)
    {
        resolvedCam = null;
        p0 = Vector3.zero;
        p1 = Vector3.zero;
        p2 = Vector3.zero;
        startRot = Quaternion.identity;
        endRot = Quaternion.identity;
        resolvedStartFov = 72f;

        if (cameraCutPullback == null) return false;

        Camera cam = cameraCutPullback.targetCamera != null && cameraCutPullback.targetCamera.cameraType == CameraType.Game
            ? cameraCutPullback.targetCamera
            : ResolveRecoilCamera();
        if (cam == null) return false;

        // 取出未叠加任何时间轴增量时的真实基准位姿（确保 SceneView Gizmo 与运行时 100% 一致）
        Transform camTf = cam.transform;
        Vector3 basePos = camTf.position;
        Quaternion baseLocalRot = camTf.localRotation;
        float baseFov = cam.fieldOfView;
        if (hasAppliedCameraRecoil && ReferenceEquals(appliedCamRef, cam))
        {
            basePos -= appliedCamPosDelta;
            if (appliedCamRotDelta != Quaternion.identity)
            {
                baseLocalRot = Quaternion.Normalize(baseLocalRot * Quaternion.Inverse(appliedCamRotDelta));
            }
            if (!cam.orthographic)
            {
                baseFov -= appliedCamFovDelta;
            }
        }

        Quaternion baseWorldRot = camTf.parent != null
            ? Quaternion.Normalize(camTf.parent.rotation * baseLocalRot)
            : baseLocalRot;

        // 计算基准水平前向（主相机原姿态几乎直望天顶，优先投影 forward，过短则用 -up 兜底，保证零跳变）
        Vector3 rawFwd = baseWorldRot * Vector3.forward;
        Vector3 horizFwd = new Vector3(rawFwd.x, 0f, rawFwd.z);
        if (horizFwd.sqrMagnitude < 1e-4f)
        {
            Vector3 rawUp = baseWorldRot * Vector3.up;
            horizFwd = new Vector3(-rawUp.x, 0f, -rawUp.z);
        }
        if (horizFwd.sqrMagnitude < 1e-4f)
        {
            horizFwd = Vector3.forward;
        }
        horizFwd.Normalize();

        Quaternion yawRot = Quaternion.AngleAxis(cameraCutPullback.yawOffsetDegrees, Vector3.up);
        horizFwd = (yawRot * horizFwd).normalized;
        Vector3 horizRight = Vector3.Cross(Vector3.up, horizFwd).normalized;

        // 若承接震退停驻位置与 FOV，则按 cut startTime 处震退偏移算出精准起飞点
        Vector3 recoilPosOffset = Vector3.zero;
        float recoilFovOffset = 0f;
        if (cameraRecoil != null && cameraRecoil.enabled && cameraCutPullback.startTime >= cameraRecoil.startTime)
        {
            bool afterEnd = cameraCutPullback.startTime > cameraRecoil.endTime;
            if (!afterEnd || cameraRecoil.holdAtEnd)
            {
                float rSpan = Mathf.Max(cameraRecoil.endTime - cameraRecoil.startTime, 0.0001f);
                float rU = Mathf.Clamp01((cameraCutPullback.startTime - cameraRecoil.startTime) / rSpan);
                float rDisp = cameraRecoil.recoilCurve != null
                    ? Mathf.Max(0f, cameraRecoil.recoilCurve.Evaluate(rU))
                    : rU;

                if (cameraCutPullback.inheritRecoilStartPosition)
                {
                    Vector3 backDir;
                    if (cameraRecoil.pushAwayFromCenter)
                    {
                        Vector3 away = basePos - transform.position;
                        backDir = away.sqrMagnitude > 0.0001f ? away.normalized : -(baseWorldRot * Vector3.forward);
                    }
                    else
                    {
                        backDir = -(baseWorldRot * Vector3.forward);
                    }
                    recoilPosOffset = backDir * (cameraRecoil.recoilDistance * rDisp);
                }

                if (cameraCutPullback.inheritStartFov && !cam.orthographic && Mathf.Abs(cameraRecoil.fovKick) > 1e-4f)
                {
                    float fovDecay = Mathf.Clamp01(cameraRecoil.fovReturnDecay);
                    float fovEnv = 1f;
                    if (fovDecay > 0.001f)
                    {
                        float dtFov = Mathf.Clamp01((rU - 0.08f) / 0.92f);
                        float smoothFov = dtFov * dtFov * (3f - 2f * dtFov);
                        fovEnv = Mathf.Lerp(1f, 1f - fovDecay, smoothFov);
                    }
                    recoilFovOffset = cameraRecoil.fovKick * rDisp * fovEnv;
                }
            }
        }

        Vector3 offset = cameraCutPullback.startOffset;
        p0 = basePos + recoilPosOffset + horizRight * offset.x + Vector3.up * offset.y + horizFwd * offset.z;

        float backDist = Mathf.Max(0f, cameraCutPullback.pullbackDistance);
        float dropH = cameraCutPullback.dropHeight;
        float latEnd = cameraCutPullback.lateralOffset;

        p2 = p0 - horizFwd * backDist - Vector3.up * dropH + horizRight * latEnd;

        float bias = Mathf.Clamp(cameraCutPullback.arcDropBias, -1.5f, 1.5f);
        float knee = Mathf.Clamp(cameraCutPullback.arcKneePosition, 0.08f, 0.92f);
        float absBias = Mathf.Clamp01(Mathf.Abs(bias));
        // bias = 0 → 中点(直线)；bias > 0 → 前段快速下沉、后段拉平缓退(下凹弧线)；bias < 0 → 先平退再下坠(上凸弧线)
        float p1BackRatio = bias >= 0f
            ? Mathf.Lerp(0.5f, knee, absBias)
            : Mathf.Lerp(0.5f, 1f - knee, absBias);
        float p1DropRatio = 0.5f + 0.5f * bias;
        float p1Lat = latEnd * 0.5f + cameraCutPullback.lateralArcBulge;

        p1 = p0 - horizFwd * (backDist * p1BackRatio) - Vector3.up * (dropH * p1DropRatio) + horizRight * p1Lat;

        Quaternion baseYawLook = Quaternion.LookRotation(horizFwd, Vector3.up);
        startRot = Quaternion.Normalize(baseYawLook * Quaternion.Euler(cameraCutPullback.cutPitchDegrees, 0f, cameraCutPullback.rollDegrees));
        endRot = Quaternion.Normalize(baseYawLook * Quaternion.Euler(cameraCutPullback.endPitchDegrees, 0f, cameraCutPullback.rollDegrees));

        resolvedStartFov = cameraCutPullback.inheritStartFov
            ? Mathf.Clamp(baseFov + recoilFovOffset, 10f, 150f)
            : Mathf.Clamp(cameraCutPullback.startFov, 10f, 150f);
        resolvedCam = cam;
        return true;
    }

    public static Vector3 EvaluateQuadraticBezier(Vector3 p0, Vector3 p1, Vector3 p2, float s)
    {
        float inv = 1f - s;
        return (inv * inv) * p0 + (2f * inv * s) * p1 + (s * s) * p2;
    }

    private void EvaluateCameraRecoil(float timeSec)
    {
        // 先严格抵消上一帧施加的增量，保证读取到的永远是相机真实基准姿态（绝不漂移或抢控制权）
        RestoreCameraRecoil();

        bool allowCutPullback = cameraCutPullback != null && cameraCutPullback.enabled
            && (Application.isPlaying || (previewInEditMode && cameraCutPullback.previewInEditMode));
        if (allowCutPullback)
        {
            bool afterCutEnd = timeSec > cameraCutPullback.endTime;
            if (timeSec < cameraCutPullback.startTime || (afterCutEnd && !cameraCutPullback.holdAtEnd))
            {
                allowCutPullback = false;
            }
        }

        bool allowRecoil = !allowCutPullback && cameraRecoil != null && cameraRecoil.enabled
            && (Application.isPlaying || (previewInEditMode && cameraRecoil.previewInEditMode));
        if (allowRecoil)
        {
            bool afterEnd = timeSec > cameraRecoil.endTime;
            if (timeSec < cameraRecoil.startTime || (afterEnd && !cameraRecoil.holdAtEnd))
            {
                allowRecoil = false;
            }
        }

        bool allowSway = cameraBumpySway != null && cameraBumpySway.enabled
            && (Application.isPlaying || (previewInEditMode && cameraBumpySway.previewInEditMode))
            && timeSec >= cameraBumpySway.startTime && timeSec <= cameraBumpySway.endTime;

        if (!allowCutPullback && !allowRecoil && !allowSway)
        {
            return;
        }

        Camera cam = null;
        if (allowCutPullback && cameraCutPullback.targetCamera != null && cameraCutPullback.targetCamera.cameraType == CameraType.Game)
        {
            cam = cameraCutPullback.targetCamera;
        }
        if (cam == null && allowRecoil)
        {
            cam = ResolveRecoilCamera();
        }
        if (cam == null && allowSway && cameraBumpySway.targetCamera != null && cameraBumpySway.targetCamera.cameraType == CameraType.Game)
        {
            cam = cameraBumpySway.targetCamera;
        }
        if (cam == null)
        {
            cam = ResolveRecoilCamera();
        }
        if (cam == null) return;

        Transform camTf = cam.transform;
        Vector3 totalPosDelta = Vector3.zero;
        Quaternion totalRotDelta = Quaternion.identity;
        float actualFovDelta = 0f;
        float clampedFov = cam.fieldOfView;
        Vector3 swayUpAxis = camTf.up;
        Vector3 swayRightAxis = camTf.right;
        float swayScale = 1f;

        if (allowCutPullback && TryGetCutPullbackControlPoints(
                out Camera cutCam,
                out Vector3 p0,
                out Vector3 p1,
                out Vector3 p2,
                out Quaternion startRot,
                out Quaternion endRot,
                out float resolvedStartFov))
        {
            if (cutCam != null)
            {
                cam = cutCam;
                camTf = cam.transform;
            }

            float span = Mathf.Max(cameraCutPullback.endTime - cameraCutPullback.startTime, 0.0001f);
            float localT = Mathf.Max(0f, timeSec - cameraCutPullback.startTime);
            float u = Mathf.Clamp01(localT / span);

            float moveS = cameraCutPullback.motionCurve != null
                ? Mathf.Clamp01(cameraCutPullback.motionCurve.Evaluate(u))
                : u;
            float fovS = cameraCutPullback.fovCurve != null
                ? Mathf.Clamp01(cameraCutPullback.fovCurve.Evaluate(u))
                : u;

            Vector3 desiredWorldPos = EvaluateQuadraticBezier(p0, p1, p2, moveS);
            Quaternion desiredWorldRot = Quaternion.Slerp(startRot, endRot, moveS);

            // 切场瞬间绝对秒数临界阻尼冲量（与轨道总时长解耦，保证瞬间抽拽顿挫干脆利落）
            float peakSec = Mathf.Clamp(cameraCutPullback.whipImpulsePeakSec, 0.03f, 0.30f);
            float impulseT = localT / peakSec;
            float whipImpulse = (impulseT > 0f && impulseT < 14f)
                ? impulseT * Mathf.Exp(1f - impulseT) * (1f - u * u)
                : 0f;

            if (whipImpulse > 1e-4f && (Mathf.Abs(cameraCutPullback.whipPitchKick) > 1e-4f || Mathf.Abs(cameraCutPullback.whipRollKick) > 1e-4f))
            {
                Quaternion whipKickRot = Quaternion.Euler(
                    cameraCutPullback.whipPitchKick * whipImpulse,
                    0f,
                    cameraCutPullback.whipRollKick * whipImpulse);
                desiredWorldRot = Quaternion.Normalize(desiredWorldRot * whipKickRot);
            }

            Quaternion desiredLocalRot = camTf.parent != null
                ? Quaternion.Normalize(Quaternion.Inverse(camTf.parent.rotation) * desiredWorldRot)
                : desiredWorldRot;

            totalPosDelta = desiredWorldPos - camTf.position;
            totalRotDelta = Quaternion.Normalize(Quaternion.Inverse(camTf.localRotation) * desiredLocalRot);

            if (!cam.orthographic)
            {
                float targetFov = Mathf.Clamp(cameraCutPullback.targetFov, 10f, 150f);
                float baseCutFov = Mathf.Lerp(resolvedStartFov, targetFov, fovS);
                float overshootFov = cameraCutPullback.fovOvershoot * whipImpulse;
                clampedFov = Mathf.Clamp(baseCutFov + overshootFov, 10f, 150f);
                actualFovDelta = clampedFov - cam.fieldOfView;
            }

            swayUpAxis = desiredWorldRot * Vector3.up;
            swayRightAxis = desiredWorldRot * Vector3.right;
            swayScale = Mathf.Max(0f, cameraCutPullback.swayMultiplier);
        }
        else if (allowRecoil)
        {
            float span = Mathf.Max(cameraRecoil.endTime - cameraRecoil.startTime, 0.0001f);
            float localT = Mathf.Max(0f, timeSec - cameraRecoil.startTime);
            float u = Mathf.Clamp01(localT / span);

            float disp = cameraRecoil.recoilCurve != null
                ? Mathf.Max(0f, cameraRecoil.recoilCurve.Evaluate(u))
                : u;

            Vector3 backDir;
            if (cameraRecoil.pushAwayFromCenter)
            {
                Vector3 away = camTf.position - transform.position;
                backDir = away.sqrMagnitude > 0.0001f ? away.normalized : -camTf.forward;
            }
            else
            {
                backDir = -camTf.forward;
            }

            totalPosDelta += backDir * (cameraRecoil.recoilDistance * disp);

            // FOV 错相呼吸：起爆初段吃满广角冲击，随后在机身微漂期间柔和回弹，营造电影感 Dolly-Zoom
            if (!cam.orthographic && Mathf.Abs(cameraRecoil.fovKick) > 1e-4f)
            {
                float fovDecay = Mathf.Clamp01(cameraRecoil.fovReturnDecay);
                float fovEnv = 1f;
                if (fovDecay > 0.001f)
                {
                    float dtFov = Mathf.Clamp01((u - 0.08f) / 0.92f);
                    float smoothFov = dtFov * dtFov * (3f - 2f * dtFov);
                    fovEnv = Mathf.Lerp(1f, 1f - fovDecay, smoothFov);
                }

                float desiredFovDelta = cameraRecoil.fovKick * disp * fovEnv;
                float baseFov = cam.fieldOfView;
                clampedFov = Mathf.Clamp(baseFov + desiredFovDelta, 10f, 150f);
                actualFovDelta = clampedFov - baseFov;
            }

            // 临界阻尼冲击微仰抬头：起爆瞬间急扬（峰值约 u=0.14），随后无回弹平滑回正至 0°
            float pitchAmt = cameraRecoil.pitchKick;
            if (Mathf.Abs(pitchAmt) > 1e-4f && u > 0f && u < 1f)
            {
                float pT = u * 6.5f;
                float pitchEnv = pT * Mathf.Exp(1f - pT) * (1f - u * u);
                float pitchDeg = pitchAmt * pitchEnv;
                if (Mathf.Abs(pitchDeg) > 1e-4f)
                {
                    // Unity 左手系中绕局部 +X 轴负角为抬头（上仰）
                    totalRotDelta = Quaternion.AngleAxis(-pitchDeg, Vector3.right);
                }
            }
        }

        if (allowSway && swayScale > 1e-4f)
        {
            float span = Mathf.Max(cameraBumpySway.endTime - cameraBumpySway.startTime, 0.0001f);
            float localT = Mathf.Max(0f, timeSec - cameraBumpySway.startTime);
            float u = Mathf.Clamp01(localT / span);
            float env = cameraBumpySway.envelopeCurve != null
                ? Mathf.Max(0f, cameraBumpySway.envelopeCurve.Evaluate(u))
                : 1f;
            float amp = env * Mathf.Max(0f, cameraBumpySway.overallStrength) * swayScale;
            if (amp > 1e-4f)
            {
                float sf = Mathf.Max(0.2f, cameraBumpySway.swayFrequency);
                float bf = Mathf.Max(0.4f, cameraBumpySway.bumpFrequency);
                float ph = Mathf.Max(0f, cameraBumpySway.potholeIntensity);
                float seed = cameraBumpySway.noiseSeed;

                float rollNoise = SampleBumpyAxis(localT, sf, bf, ph, seed + 3.1f);
                float pitchNoise = SampleBumpyAxis(localT, sf * 1.12f, bf * 1.08f, ph, seed + 19.7f);
                float yawNoise = SampleBumpyAxis(localT, sf * 0.78f, bf * 0.85f, ph * 0.7f, seed + 41.3f);
                float bounceExtra = SampleBumpyAxis(localT, sf * 1.25f, bf * 1.15f, ph, seed + 73.1f);

                Quaternion swayRot = Quaternion.Euler(
                    pitchNoise * cameraBumpySway.pitchDegrees * amp,
                    yawNoise * cameraBumpySway.yawDegrees * amp,
                    rollNoise * cameraBumpySway.rollDegrees * amp);
                totalRotDelta = Quaternion.Normalize(totalRotDelta * swayRot);

                float bounce = (pitchNoise * 0.65f + bounceExtra * 0.45f) * cameraBumpySway.verticalBounce * amp;
                float lurch = (rollNoise * 0.55f + yawNoise * 0.45f) * cameraBumpySway.lateralLurch * amp;
                totalPosDelta += swayUpAxis * bounce + swayRightAxis * lurch;
            }
        }

        bool hasRot = totalRotDelta != Quaternion.identity;
        if (totalPosDelta.sqrMagnitude <= 1e-10f && !hasRot && Mathf.Abs(actualFovDelta) <= 1e-5f)
        {
            return;
        }

        camTf.position += totalPosDelta;
        if (hasRot)
        {
            camTf.localRotation = Quaternion.Normalize(camTf.localRotation * totalRotDelta);
        }
        if (!cam.orthographic)
        {
            cam.fieldOfView = clampedFov;
        }

        appliedCamRef = cam;
        appliedCamPosDelta = totalPosDelta;
        appliedCamRotDelta = totalRotDelta;
        appliedCamFovDelta = actualFovDelta;
        // 用含抖动的最终机位校正近景，整条轨迹始终按相同深度比例投影。
        if (stage2RainPrepared && rainUltra != null) rainUltra.SetPositionAndRotation(camTf.position,camTf.rotation);
        if (stage2RainPrepared && rainMid != null) rainMid.position = camTf.position * (1f - rainMid.localScale.x);
        if (stage2RainPrepared && rainFar != null) rainFar.position = camTf.position * (1f - rainFar.localScale.x);
        if (stage2RainPrepared && rainClose != null) rainClose.position = Vector3.Lerp(camTf.position,rainForeground.position,rainClose.localScale.x);
        hasAppliedCameraRecoil = true;
    }

    private void ClearOnlyCloudEyePulse()
    {
        if (cloudEyePulseActive)
        {
            cloudEyePulseActive = false;
            CloudExerRendererFeatureV3.ClearSuperstormPulse(this);
        }
    }

    public void RestoreMeteorEmergence()
    {
        ClearOnlyCloudEyePulse();
    }

    public void RestoreYHSmoke()
    {
        if (!hasAppliedMeteorState) return;

        if (!Application.isPlaying && cachedMeteorParticles != null)
        {
            for (int i = 0; i < cachedMeteorParticles.Length; i++)
            {
                if (cachedMeteorParticles[i] != null)
                {
                    cachedMeteorParticles[i].Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
                }
            }
        }

        if (appliedRockVisual != null)
        {
            appliedRockVisual.localRotation = savedRockLocalRot;
        }

        if (appliedMeteorRoot != null)
        {
            if (cachedMainBowShock != null)
            {
                cachedMainBowShock.RestoreParentSmokeLod();
            }
            appliedMeteorRoot.position = savedMeteorPos;
            appliedMeteorRoot.rotation = savedMeteorRot;
            appliedMeteorRoot.localScale = savedMeteorScale;
            if (appliedMeteorRoot.gameObject.activeSelf != savedMeteorActive)
            {
                appliedMeteorRoot.gameObject.SetActive(savedMeteorActive);
            }
        }

        appliedMeteorRoot = null;
        appliedRockVisual = null;
        cachedMeteorParticles = null;
        cachedMainBowShock = null;
        cachedMainFragments = null;
        hasAppliedMeteorState = false;
        meteorWasVisibleInPlay = false;
        lastMeteorAgeInPlay = -1f;
    }

    public Transform ResolveYHSmokeRoot()
    {
        if (yhSmokeTrack != null && yhSmokeTrack.targetRoot != null)
        {
            return yhSmokeTrack.targetRoot;
        }

        if (meteorEmergence != null && meteorEmergence.meteorRoot != null)
        {
            return meteorEmergence.meteorRoot;
        }

        if (cachedFallbackMeteorRoot != null)
        {
            return cachedFallbackMeteorRoot;
        }

        if (!searchedFallbackMeteorRoot || !Application.isPlaying)
        {
            Scene sc = gameObject.scene;
            if (sc.IsValid())
            {
                GameObject[] roots = sc.GetRootGameObjects();
                for (int i = 0; i < roots.Length; i++)
                {
                    GameObject go = roots[i];
                    if (go != null && go.name == "YHSmoke")
                    {
                        cachedFallbackMeteorRoot = go.transform;
                        searchedFallbackMeteorRoot = true;
                        break;
                    }
                }
            }

            if (cachedFallbackMeteorRoot == null)
            {
                GameObject smokeObj = GameObject.Find("YHSmoke");
                if (smokeObj != null) cachedFallbackMeteorRoot = smokeObj.transform;
            }

            if (Application.isPlaying)
            {
                searchedFallbackMeteorRoot = true;
            }
        }

        return cachedFallbackMeteorRoot;
    }

    private Transform ResolveYHSmokeRock(Transform root)
    {
        if (yhSmokeTrack != null && yhSmokeTrack.rockVisual != null)
        {
            return yhSmokeTrack.rockVisual;
        }
        if (meteorEmergence != null && meteorEmergence.rockVisual != null)
        {
            return meteorEmergence.rockVisual;
        }
        return FindMeteorRockChild(root);
    }

    private void EnsureYHSmokeSnapshot(Transform root, Transform explicitRock)
    {
        if (hasAppliedMeteorState && ReferenceEquals(appliedMeteorRoot, root))
        {
            Transform resolvedRock = explicitRock != null ? explicitRock : FindMeteorRockChild(root);
            if (!ReferenceEquals(appliedRockVisual, resolvedRock))
            {
                if (appliedRockVisual != null) appliedRockVisual.localRotation = savedRockLocalRot;
                appliedRockVisual = resolvedRock;
                savedRockLocalRot = resolvedRock != null ? resolvedRock.localRotation : Quaternion.identity;
            }
            return;
        }

        if (hasAppliedMeteorState)
        {
            RestoreYHSmoke();
        }

        if (root == null) return;

        appliedMeteorRoot = root;
        savedMeteorPos = root.position;
        savedMeteorRot = root.rotation;
        savedMeteorScale = root.localScale;
        savedMeteorActive = root.gameObject.activeSelf;

        appliedRockVisual = explicitRock != null ? explicitRock : FindMeteorRockChild(root);
        savedRockLocalRot = appliedRockVisual != null ? appliedRockVisual.localRotation : Quaternion.identity;
        cachedMeteorParticles = root.GetComponentsInChildren<ParticleSystem>(includeInactive: true);
        cachedMainBowShock = root.GetComponentInChildren<MeteorBowShock>(includeInactive: true);
        cachedMainFragments = root.GetComponentInChildren<MeteorSecondaryFragments>(includeInactive: true);
        hasAppliedMeteorState = true;
        meteorWasVisibleInPlay = false;
        lastMeteorAgeInPlay = -1f;
    }

    private struct FixedCameraBasis
    {
        public Vector3 origin;
        public Vector3 forward;
        public Vector3 right;
        public Vector3 up;
        public float fov;
        public float aspect;
        public bool ortho;
        public float orthoSize;
        public bool hasCamera;

        public Vector3 ProjectViewportPoint(float depth, Vector2 vp, bool useViewportAnchor, Vector2 lateralOffset)
        {
            Vector3 pos = origin + forward * depth;
            if (hasCamera && useViewportAnchor)
            {
                float halfH = ortho ? orthoSize : Mathf.Tan(fov * 0.5f * Mathf.Deg2Rad) * depth;
                float halfW = halfH * aspect;
                float ndcX = (vp.x - 0.5f) * 2f;
                float ndcY = (vp.y - 0.5f) * 2f;
                pos += right * (ndcX * halfW) + up * (ndcY * halfH);
            }
            pos += right * lateralOffset.x + up * lateralOffset.y;
            return pos;
        }
    }

    private FixedCameraBasis ResolveFixedYHSmokeCameraBasis(bool followMainCameraAxis)
    {
        FixedCameraBasis basis = new FixedCameraBasis
        {
            origin = transform.position,
            forward = Vector3.up,
            right = Vector3.right,
            up = Vector3.forward,
            fov = 60f,
            aspect = 16f / 9f,
            ortho = false,
            orthoSize = 5f,
            hasCamera = false
        };

        if (!followMainCameraAxis) return basis;

        Camera cam = ResolveRecoilCamera();
        if (cam == null) return basis;

        // 读取已无损归位的基准相机，并直接锁定到爆炸震退定格后的最终视锥（u=1），
        // 保证所有陨石的 startPos 与 endPos 在世界空间纹丝不动，绝不因相机震退而中途折弯
        Transform camTf = cam.transform;
        basis.origin = camTf.position;
        basis.forward = camTf.forward;
        basis.right = camTf.right;
        basis.up = camTf.up;
        basis.fov = cam.fieldOfView;
        basis.aspect = Mathf.Max(cam.aspect, 0.1f);
        basis.ortho = cam.orthographic;
        basis.orthoSize = cam.orthographicSize;
        basis.hasCamera = true;

        if (cameraRecoil != null && cameraRecoil.enabled && cameraRecoil.holdAtEnd)
        {
            float endDisp = cameraRecoil.recoilCurve != null
                ? Mathf.Max(0f, cameraRecoil.recoilCurve.Evaluate(1f))
                : 1f;
            Vector3 backDir;
            if (cameraRecoil.pushAwayFromCenter)
            {
                Vector3 away = basis.origin - transform.position;
                backDir = away.sqrMagnitude > 0.0001f ? away.normalized : -basis.forward;
            }
            else
            {
                backDir = -basis.forward;
            }
            basis.origin += backDir * (cameraRecoil.recoilDistance * endDisp);

            if (!basis.ortho && Mathf.Abs(cameraRecoil.fovKick) > 1e-4f)
            {
                float endFovEnv = 1f - Mathf.Clamp01(cameraRecoil.fovReturnDecay);
                basis.fov = Mathf.Clamp(basis.fov + cameraRecoil.fovKick * endDisp * endFovEnv, 10f, 150f);
            }
        }

        return basis;
    }

    private static Transform FindMeteorRockChild(Transform root)
    {
        if (root == null) return null;
        for (int i = 0; i < root.childCount; i++)
        {
            Transform child = root.GetChild(i);
            if (child == null) continue;
            string n = child.name;
            if (n.IndexOf("BowShock", StringComparison.OrdinalIgnoreCase) >= 0
                || n.IndexOf("Fragment", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                continue;
            }
            if (n.IndexOf("MeteorRock", StringComparison.OrdinalIgnoreCase) >= 0
                || n.IndexOf("陨石", StringComparison.OrdinalIgnoreCase) >= 0
                || n.IndexOf("Rock", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return child;
            }
        }
        return null;
    }

    private void EvaluateMeteorEmergence(float timeSec)
    {
        if (meteorEmergence == null || !meteorEmergence.enabled)
        {
            RestoreMeteorEmergence();
            return;
        }

        if (!Application.isPlaying && (!previewInEditMode || !meteorEmergence.previewInEditMode))
        {
            RestoreMeteorEmergence();
            return;
        }

        float start = meteorEmergence.startTime;
        float end = Mathf.Max(meteorEmergence.endTime, start + 0.05f);
        float span = end - start;
        bool inWindow = timeSec >= start && timeSec <= end;
        float u = inWindow ? Mathf.Clamp01((timeSec - start) / span) : (timeSec < start ? 0f : 1f);

        // 超级风暴云洞动态炸开 + 炽热金橙白核联动（纯非破坏性全局脉冲覆盖；YHSmoke 已独立至 yhSmokeTrack 轨道控制）
        if (inWindow && meteorEmergence.linkCloudEyeBreach)
        {
            float eyeOpen = meteorEmergence.eyeOpenCurve != null
                ? Mathf.Clamp01(meteorEmergence.eyeOpenCurve.Evaluate(u))
                : 1f;
            float colorBlend = meteorEmergence.glowColorBlendCurve != null
                ? Mathf.Clamp01(meteorEmergence.glowColorBlendCurve.Evaluate(u))
                : eyeOpen;

            if (eyeOpen > 0.001f || colorBlend > 0.001f)
            {
                cloudEyePulseActive = true;
                CloudExerRendererFeatureV3.SetSuperstormPulse(this, new CloudExerRendererFeatureV3.SuperstormCinematicPulse
                {
                    active = true,
                    eyeOpenAmount = eyeOpen,
                    eyeRadiusBoost = meteorEmergence.eyeRadiusBoost * eyeOpen,
                    glowIntensityAdd = meteorEmergence.glowIntensityAdd * eyeOpen,
                    glowColorBlend = colorBlend,
                    breachGlowColor = meteorEmergence.breachGlowColor,
                    breachCoreColor = meteorEmergence.breachCoreColor
                });
            }
            else
            {
                ClearOnlyCloudEyePulse();
            }
        }
        else
        {
            ClearOnlyCloudEyePulse();
        }
    }

    private void EvaluateYHSmoke(float timeSec)
    {
        if (yhSmokeTrack == null || !yhSmokeTrack.enabled)
        {
            RestoreYHSmoke();
            return;
        }

        if (!Application.isPlaying && (!previewInEditMode || !yhSmokeTrack.previewInEditMode))
        {
            RestoreYHSmoke();
            return;
        }

        Transform root = ResolveYHSmokeRoot();
        if (root == null)
        {
            if (hasAppliedMeteorState) RestoreYHSmoke();
            return;
        }

        EnsureYHSmokeSnapshot(root, ResolveYHSmokeRock(root));

        float start = yhSmokeTrack.startTime;
        float end = Mathf.Max(yhSmokeTrack.endTime, start + 0.05f);
        bool inWindow = timeSec >= start && timeSec <= end;

        if (!inWindow)
        {
            if (yhSmokeTrack.hideOutsideWindow)
            {
                if (root.gameObject.activeSelf)
                {
                    root.gameObject.SetActive(false);
                }
                meteorWasVisibleInPlay = false;
                lastMeteorAgeInPlay = -1f;
            }
            else
            {
                RestoreYHSmoke();
            }
            return;
        }

        float span = end - start;
        float u = Mathf.Clamp01((timeSec - start) / span);
        float meteorAgeSec = Mathf.Max(0f, timeSec - start);
        float baseSizeMul = Mathf.Max(0.01f, yhSmokeTrack.overallScale);

        if (yhSmokeTrack.drivePlungeTrajectory)
        {
            float diveT = (yhSmokeTrack.diveProgressCurve != null && yhSmokeTrack.diveProgressCurve.length > 0)
                ? Mathf.Clamp01(yhSmokeTrack.diveProgressCurve.Evaluate(u))
                : u;
            float curveScaleMul = (yhSmokeTrack.scaleCurve != null && yhSmokeTrack.scaleCurve.length > 0)
                ? Mathf.Max(0.01f, yhSmokeTrack.scaleCurve.Evaluate(u))
                : 1f;

            FixedCameraBasis basis = ResolveFixedYHSmokeCameraBasis(yhSmokeTrack.followMainCameraAxis);
            Vector2 startVp = yhSmokeTrack.startViewport;
            Vector2 endVp = yhSmokeTrack.startViewport + yhSmokeTrack.endViewportDelta;
            Vector3 startPos = basis.ProjectViewportPoint(yhSmokeTrack.spawnDistance, startVp, yhSmokeTrack.useScreenViewportAnchor, yhSmokeTrack.lateralOffset);
            Vector3 endPos = basis.ProjectViewportPoint(yhSmokeTrack.endDistance, endVp, yhSmokeTrack.useScreenViewportAnchor, yhSmokeTrack.lateralOffset);

            // 严格沿世界空间 3D 直线 startPos -> endPos 推进：透视投影下画面轨迹与 3D 速度方向全程 100% 笔直，绝不拐弯
            Vector3 targetPos = Vector3.Lerp(startPos, endPos, diveT);

            root.position = targetPos;
            root.localScale = savedMeteorScale * (baseSizeMul * curveScaleMul);

            if (yhSmokeTrack.alignMeteorForward)
            {
                // MeteorBowShock 局部 -Z 为迎风鼻尖，+Z 为拖尾方向：全程共线指向起点高空
                Vector3 tailDir = startPos - endPos;
                if (tailDir.sqrMagnitude < 0.0001f)
                {
                    tailDir = targetPos - basis.origin;
                }
                if (tailDir.sqrMagnitude < 0.0001f)
                {
                    tailDir = basis.forward;
                }
                tailDir.Normalize();
                Vector3 upRef = Vector3.Cross(tailDir, basis.right).sqrMagnitude > 0.001f ? basis.up : Vector3.forward;
                root.rotation = Quaternion.LookRotation(tailDir, upRef);
            }
            else
            {
                root.rotation = savedMeteorRot;
            }
        }
        else
        {
            root.position = savedMeteorPos;
            root.rotation = savedMeteorRot;
            root.localScale = savedMeteorScale * baseSizeMul;
        }

        if (appliedRockVisual != null)
        {
            if (yhSmokeTrack.rockSpinSpeed.sqrMagnitude > 0.0001f)
            {
                appliedRockVisual.localRotation = savedRockLocalRot * Quaternion.Euler(yhSmokeTrack.rockSpinSpeed * meteorAgeSec);
            }
            else
            {
                appliedRockVisual.localRotation = savedRockLocalRot;
            }
        }

        if (Application.isPlaying)
        {
            bool restarted = !meteorWasVisibleInPlay || meteorAgeSec + 0.05f < lastMeteorAgeInPlay;
            if (!root.gameObject.activeSelf)
            {
                root.gameObject.SetActive(true);
            }
            if (cachedMainBowShock != null) cachedMainBowShock.RefreshLodNow();
            if (cachedMainFragments != null) cachedMainFragments.RefreshLodNow();
            if (restarted && cachedMeteorParticles != null)
            {
                for (int i = 0; i < cachedMeteorParticles.Length; i++)
                {
                    ParticleSystem ps = cachedMeteorParticles[i];
                    if (ps == null) continue;
                    ps.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
                    ps.Play(false);
                }
            }
            meteorWasVisibleInPlay = true;
            lastMeteorAgeInPlay = meteorAgeSec;
        }
        else
        {
            if (!root.gameObject.activeSelf)
            {
                root.gameObject.SetActive(true);
            }
            if (cachedMainBowShock != null) cachedMainBowShock.RefreshLodNow();
            if (cachedMainFragments != null) cachedMainFragments.RefreshLodNow();
            if (yhSmokeTrack.simulateParticlesInEditMode && cachedMeteorParticles != null)
            {
                for (int i = 0; i < cachedMeteorParticles.Length; i++)
                {
                    ParticleSystem ps = cachedMeteorParticles[i];
                    if (ps == null) continue;
                    ps.Simulate(meteorAgeSec, withChildren: false, restart: true, fixedTimeStep: false);
                }
            }
        }
    }

    private static float SwarmHash01(int seed, int index, int channel)
    {
        unchecked
        {
            uint h = (uint)(seed * 73856093 ^ index * 19349663 ^ channel * 83492791);
            h ^= h >> 16;
            h *= 0x7feb352du;
            h ^= h >> 15;
            h *= 0x846ca68bu;
            h ^= h >> 16;
            return (h & 0x00ffffffu) / 16777215f;
        }
    }

    private static void SetHideFlagsRecursive(GameObject go, HideFlags flags)
    {
        if (go == null) return;
        go.hideFlags = flags;
        Transform tf = go.transform;
        for (int i = 0; i < tf.childCount; i++)
        {
            SetHideFlagsRecursive(tf.GetChild(i).gameObject, flags);
        }
    }

    public Transform ResolveSwarmTemplate()
    {
        if (meteorSwarm != null && meteorSwarm.templateOverride != null)
        {
            return meteorSwarm.templateOverride;
        }
        return ResolveYHSmokeRoot();
    }

    public void RebuildMeteorSwarmPool()
    {
        RestoreMeteorSwarm();
    }

    public void RestoreMeteorSwarm()
    {
        for (int i = 0; i < swarmSlots.Count; i++)
        {
            SwarmSlot slot = swarmSlots[i];
            if (slot == null) continue;
            if (slot.bowShock != null) slot.bowShock.RestoreParentSmokeLod();
            if (slot.root != null)
            {
                if (Application.isPlaying) Destroy(slot.root.gameObject);
                else DestroyImmediate(slot.root.gameObject);
            }
        }
        swarmSlots.Clear();

        if (swarmPoolRoot != null)
        {
            if (Application.isPlaying) Destroy(swarmPoolRoot);
            else DestroyImmediate(swarmPoolRoot);
            swarmPoolRoot = null;
        }

        foreach (Material mat in rainSmokeMaterials.Values)
        {
            if (Application.isPlaying) Destroy(mat);
            else DestroyImmediate(mat);
        }
        rainSmokeMaterials.Clear();
        rainForeground = rainClose = rainMid = rainFar = rainUltra = rainUltraCamera = null;
        swarmPoolTemplateRef = null;
        stage2RainPrepared = false;
        lastSwarmLodStats = default;
    }

    private void HideAllSwarmSlots()
    {
        stage2RainPrepared = false;
        for (int i = 0; i < swarmSlots.Count; i++)
        {
            SwarmSlot slot = swarmSlots[i];
            if (slot == null || slot.root == null) continue;
            if (slot.root.gameObject.activeSelf)
            {
                slot.root.gameObject.SetActive(false);
            }
            slot.wasVisibleInPlay = false;
            slot.lastAgeInPlay = -1f;
        }
    }

    private void EnsureLayeredSwarmPool(Transform template,int firstRainSlot,int total)
    {
        Stage2RainSettings rain = meteorSwarm.Rain;
        if (rainPoolFirstSlot != firstRainSlot || rainPoolCount != total || rainPoolNear != rain.near.count ||
            rainPoolMid != rain.mid.count || rainPoolUltra != rain.ultra.count || rainPoolSmokeSource != meteorSwarm.rainSmokeSource) RestoreMeteorSwarm();
        rainPoolFirstSlot = firstRainSlot;
        rainPoolCount = total;
        rainPoolNear = rain.near.count;
        rainPoolMid = rain.mid.count;
        rainPoolUltra = rain.ultra.count;
        rainPoolSmokeSource = meteorSwarm.rainSmokeSource;
        EnsureSwarmPool(template,firstRainSlot + total);
    }

    private void EnsureSwarmPool(Transform template, int desiredCount)
    {
        if (template == null || desiredCount <= 0)
        {
            RestoreMeteorSwarm();
            return;
        }

        if (swarmPoolRoot == null || !ReferenceEquals(swarmPoolTemplateRef, template))
        {
            RestoreMeteorSwarm();
            swarmPoolRoot = new GameObject("[YHSmokeSwarmPool_Transient]");
            swarmPoolRoot.hideFlags = HideFlags.HideAndDontSave;
            swarmPoolRoot.SetActive(false); // 克隆先保持未激活，避免在装配时启动粒子和激波。
            swarmPoolTemplateRef = template;
        }

        while (swarmSlots.Count > desiredCount)
        {
            int lastIdx = swarmSlots.Count - 1;
            SwarmSlot extra = swarmSlots[lastIdx];
            swarmSlots.RemoveAt(lastIdx);
            if (extra != null)
            {
                if (extra.bowShock != null) extra.bowShock.RestoreParentSmokeLod();
                if (extra.root != null)
                {
                    if (Application.isPlaying) Destroy(extra.root.gameObject);
                    else DestroyImmediate(extra.root.gameObject);
                }
            }
        }

        if (swarmSlots.Count >= desiredCount) return;

        // 克隆前临时将模板复原到干净原始缩放与满血粒子发射基准，避免克隆继承预览中缩放/LOD 态
        MeteorBowShock tplBowShock = template.GetComponentInChildren<MeteorBowShock>(includeInactive: true);
        if (tplBowShock != null) tplBowShock.RestoreParentSmokeLod();

        Vector3 curTplScale = template.localScale;
        Vector3 cleanScale = (hasAppliedMeteorState && ReferenceEquals(template, appliedMeteorRoot))
            ? savedMeteorScale
            : curTplScale;
        Transform tplRock = FindMeteorRockChild(template);
        Quaternion curRockRot = tplRock != null ? tplRock.localRotation : Quaternion.identity;
        Quaternion cleanRockRot = (hasAppliedMeteorState && ReferenceEquals(tplRock, appliedRockVisual))
            ? savedRockLocalRot
            : curRockRot;

        template.localScale = cleanScale;
        if (tplRock != null) tplRock.localRotation = cleanRockRot;

        Transform rainSmokeSource = rainPoolCount > 0 ? meteorSwarm.rainSmokeSource : null;
        if (rainSmokeSource == template || (rainSmokeSource != null && !rainSmokeSource.TryGetComponent<ParticleSystem>(out _))) rainSmokeSource = null;
        if (rainPoolCount > 0 && rainSmokeSource == null) rainSmokeSource = template.Find("Prefab_Smoke_Normal_Based_Lit_2");
        int smokeChildIndex = rainSmokeSource != null && rainSmokeSource.parent == template ? rainSmokeSource.GetSiblingIndex() : -1;

        try
        {
            while (swarmSlots.Count < desiredCount)
            {
                int offset = swarmSlots.Count - rainPoolFirstSlot;
                bool isRainSlot = rainPoolCount > 0 && offset >= 0;
                bool ultra = isRainSlot && offset >= rainPoolCount - rainPoolUltra; // 独立追加，原三层的索引不变
                int layer = ultra || offset < rainPoolNear ? 0 : offset < rainPoolNear + rainPoolMid ? 1 : 2;
                bool shockOnly = isRainSlot && layer > 0 && tplBowShock != null && tplBowShock.transform != template;
                // 中远景仅复制激波，按 LOD 共用网格与实例化材质，省去逐颗烟雾和碎片。
                GameObject cloneGo = Instantiate(shockOnly ? tplBowShock.gameObject : template.gameObject,swarmPoolRoot.transform);
                cloneGo.name = $"YHSmoke_Swarm_{swarmSlots.Count:00}";
                cloneGo.SetActive(false);
                SetHideFlagsRecursive(cloneGo, HideFlags.HideAndDontSave);

                Transform cloneTf = cloneGo.transform;
                ParticleSystem rainSmoke = null;
                if (isRainSlot && !shockOnly && rainSmokeSource != null)
                {
                    Transform smoke = smokeChildIndex >= 0 ? cloneTf.GetChild(smokeChildIndex) : Instantiate(rainSmokeSource,cloneTf,false);
                    SetHideFlagsRecursive(smoke.gameObject,HideFlags.HideAndDontSave);
                    smoke.gameObject.SetActive(true);
                    rainSmoke = smoke.GetComponent<ParticleSystem>();
                }
                Transform cloneRock = shockOnly ? null : FindMeteorRockChild(cloneTf);
                SwarmSlot slot = new SwarmSlot
                {
                    root = cloneTf,
                    rockVisual = cloneRock,
                    savedRockLocalRot = cloneRock != null ? cloneRock.localRotation : Quaternion.identity,
                    baseScale = cleanScale,
                    particles = cloneTf.GetComponentsInChildren<ParticleSystem>(includeInactive: true),
                    rainSmoke = rainSmoke,
                    particlesRefreshedAfterEnable = false,
                    bowShock = cloneTf.GetComponentInChildren<MeteorBowShock>(includeInactive: true),
                    fragments = cloneTf.GetComponentInChildren<MeteorSecondaryFragments>(includeInactive: true)
                };
                if (ultra)
                {
                    if (rainUltra == null)
                    {
                        rainUltra = new GameObject("RainUltra") { hideFlags = HideFlags.HideAndDontSave }.transform;
                        rainUltra.SetParent(swarmPoolRoot.transform,false);
                        rainUltra.localScale = Vector3.one * UltraScale;
                    }
                    cloneTf.SetParent(rainUltra,false);
                }
                else if (isRainSlot && layer == 0)
                {
                    if (rainForeground == null)
                    {
                        rainForeground = new GameObject("RainForeground") { hideFlags = HideFlags.HideAndDontSave }.transform;
                        rainForeground.SetParent(swarmPoolRoot.transform,false);
                    }
                    cloneTf.SetParent(rainForeground,false);
                }
                else if (isRainSlot)
                {
                    ref Transform group = ref (layer == 1 ? ref rainMid : ref rainFar);
                    if (group == null)
                    {
                        group = new GameObject(layer == 1 ? "RainMid" : "RainFar") { hideFlags = HideFlags.HideAndDontSave }.transform;
                        group.SetParent(swarmPoolRoot.transform,false);
                    }
                    cloneTf.SetParent(group,false);
                    if (shockOnly) slot.bowShock.useRainPathSpeed = true;
                }
                if (isRainSlot) ConfigureStage2RainSlot(slot,layer);
                swarmSlots.Add(slot);
            }
        }
        finally
        {
            swarmPoolRoot.SetActive(true);
            template.localScale = curTplScale;
            if (tplRock != null) tplRock.localRotation = curRockRot;
            if (tplBowShock != null && template.gameObject.activeInHierarchy)
            {
                tplBowShock.RefreshLodNow();
            }
        }
    }

    public void SyncUnifiedLodThresholds(float lod1Dist, float lod2Dist, float cullDist, bool syncSmokeLod, float smokeLod1Scale, float smokeLod2Scale)
    {
        Transform tpl = ResolveSwarmTemplate();
        MeteorBowShock tplBs = tpl != null ? tpl.GetComponentInChildren<MeteorBowShock>(includeInactive: true) : null;
        if (tplBs != null)
        {
            tplBs.lod1Distance = lod1Dist;
            tplBs.lod2Distance = lod2Dist;
            tplBs.cullDistance = cullDist;
            tplBs.syncParentSmokeLod = syncSmokeLod;
            tplBs.smokeLod1EmissionScale = smokeLod1Scale;
            tplBs.smokeLod2EmissionScale = smokeLod2Scale;
            tplBs.RefreshLodNow();
        }
        MeteorSecondaryFragments tplFrag = tpl != null ? tpl.GetComponentInChildren<MeteorSecondaryFragments>(includeInactive: true) : null;
        if (tplFrag != null) tplFrag.RefreshLodNow();

        for (int i = 0; i < swarmSlots.Count; i++)
        {
            SwarmSlot slot = swarmSlots[i];
            if (slot == null) continue;
            if (slot.bowShock != null)
            {
                slot.bowShock.lod1Distance = lod1Dist;
                slot.bowShock.lod2Distance = lod2Dist;
                slot.bowShock.cullDistance = cullDist;
                slot.bowShock.syncParentSmokeLod = syncSmokeLod;
                slot.bowShock.smokeLod1EmissionScale = smokeLod1Scale;
                slot.bowShock.smokeLod2EmissionScale = smokeLod2Scale;
                if (slot.root != null && slot.root.gameObject.activeInHierarchy)
                {
                    slot.bowShock.RefreshLodNow();
                }
            }
            if (slot.fragments != null && slot.root != null && slot.root.gameObject.activeInHierarchy)
            {
                slot.fragments.RefreshLodNow();
            }
        }
    }

    private void AccumulateLodStat(ref SwarmLodStats stats, MeteorBowShock bs)
    {
        stats.totalActive++;
        int tier = bs != null ? bs.CurrentLodLevel : 0;
        if (tier <= 0) stats.lod0Count++;
        else if (tier == 1) stats.lod1Count++;
        else if (tier == 2) stats.lod2Count++;
        else stats.culledCount++;
    }

    private int GetStage2RainCount()
    {
        return meteorSwarm.rainAfterCut && cameraCutPullback != null && cameraCutPullback.enabled
            ? meteorSwarm.Rain.Total : 0;
    }

    private void PrepareStage2Rain(FixedCameraBasis basis,FixedCameraBasis startBasis,int firstSlot,float start,float end)
    {
        HideAllSwarmSlots();
        Stage2RainSettings rain = meteorSwarm.Rain;
        int closeCount = Mathf.Clamp(rain.closeCount,0,rain.near.count), selected = 0;
        int margin = Mathf.Min(rain.near.count / 4,(rain.near.count - closeCount) / 2);
        if (rainForeground != null) rainForeground.localScale = Vector3.one * rain.foregroundScale;
        if (closeCount > 0 && rainClose == null)
        {
            rainClose = new GameObject("RainClose") { hideFlags = HideFlags.HideAndDontSave }.transform;
            rainClose.SetParent(rainForeground,false);
        }
        if (rainClose != null) rainClose.localScale = Vector3.one * rain.closeRatio;
        foreach (Material mat in rainSmokeMaterials.Values) mat.SetFloat(FireAgeScaleId,3f / rain.fireDuration);
        float midExtent = 0f, farExtent = 0f;
        int slotIndex = firstSlot, seed = rain.seed;
        Vector3 groundForward = Vector3.ProjectOnPlane(basis.forward,Vector3.up).normalized;
        Vector3 groundRight = Vector3.Cross(Vector3.up,groundForward);
        for (int layer = 0; layer < 4; layer++)
        {
            bool ultra = layer == 3;
            if (ultra) seed = rain.ultraSeed;
            RainLayer settings = ultra ? rain.ultra : layer == 0 ? rain.near : layer == 1 ? rain.mid : rain.far;
            int layerCount = settings.count;
            Vector2 depthRange = settings.depth;
            float top = settings.top, bottom = settings.bottom, scale = settings.scale;
            for (int column = 0; column < layerCount; column++,slotIndex++)
            {
                int index = column < (9 << layer) ? (12 + 9 * ((1 << layer) - 1)) + column : 100 + layer * 100 + column; // 固定各层随机序列，保留原构图
                SwarmSlot slot = swarmSlots[slotIndex];
                float fraction = closeCount > 1 ? (float)selected / (closeCount - 1) : 0.5f;
                bool close = layer == 0 && selected < closeCount && column == Mathf.RoundToInt(Mathf.Lerp(margin,layerCount - 1 - margin,fraction));
                if (close) selected++;
                if (layer == 0)
                {
                    Transform parent = close ? rainClose : rainForeground;
                    if (slot.root.parent != parent)
                    {
                        slot.root.SetParent(parent,false);
                        foreach (ParticleSystem ps in slot.particles)
                        {
                            if (ps == null) continue;
                            var main = ps.main;
                            if (main.simulationSpace == ParticleSystemSimulationSpace.Custom) main.customSimulationSpace = parent;
                        }
                    }
                }
                if (slot.bowShock != null)
                {
                    bool detailedMid = layer == 1 && !rain.simpleMidRain;
                    slot.bowShock.detailedMidRain = detailedMid;
                    slot.bowShock.outerRadius = detailedMid ? settings.radius * 1.25f : settings.radius;
                    slot.bowShock.maxSpeedStrength = 0.95f * rain.brightness;
                    slot.bowShock.idleStrength = 0.52f * rain.brightness;
                }
                if ((layer == 0 || ultra) && slot.fragments != null)
                {
                    slot.fragments.gameObject.SetActive(rain.fragments);
                    slot.fragments.rainLife = rain.fragmentLife;
                    slot.fragments.rainSpeed = rain.fragmentSpeed;
                    slot.fragments.rainNoise = rain.fragmentNoise;
                    slot.fragments.rainTrail = rain.fragmentTrail;
                    slot.particlesRefreshedAfterEnable = false;
                }
                Vector3 cutPosition;
                float phase;
                if (ultra)
                {
                    // 相机局部坐标中只改变 XY，起终点共用同一深度，镜头后拉也不会迎面飞来。
                    bool left = column == 0 || (column > 2 && column % 2 == 1);
                    int rank = column / 2, sideCount = left ? Mathf.Max(1,layerCount / 2) : (layerCount + 1) / 2;
                    float room = left ? rain.ultraLeft : 1f - rain.ultraRight;
                    float spacing = Mathf.Min(rain.ultraSpacing,room / Mathf.Max(1,sideCount - 1));
                    float x = left ? rain.ultraLeft - rank * spacing : rain.ultraRight + rank * spacing;
                    float depth = Mathf.Lerp(depthRange.x,depthRange.y,SwarmHash01(seed,index,1)) / UltraScale;
                    float startH = startBasis.ortho ? startBasis.orthoSize / UltraScale : depth * Mathf.Tan(startBasis.fov * 0.5f * Mathf.Deg2Rad);
                    float endH = basis.ortho ? basis.orthoSize / UltraScale : depth * Mathf.Tan(basis.fov * 0.5f * Mathf.Deg2Rad);
                    phase = SwarmHash01(seed,index,11) * 2f - 1f;
                    float fromY = top + rain.ultraJitter * phase;
                    float toY = Mathf.Min(fromY - 0.12f,bottom + rain.ultraJitter * (2f * SwarmHash01(seed,index,7) - 1f));
                    cutPosition = new Vector3((2f * x - 1f) * startH * basis.aspect,(2f * fromY - 1f) * startH,depth);
                    float drop = Mathf.Max(0.1f * endH,cutPosition.y - (2f * toY - 1f) * endH);
                    float slope = Mathf.Tan(rain.ultraTilt * Mathf.Deg2Rad) * (left ? -1f : 1f);
                    slot.rainTo = cutPosition + new Vector3(drop * slope,-drop,0f);
                }
                else
                {
                    float cell = (column + Mathf.Lerp(0.12f,0.88f,SwarmHash01(seed,index,0))) / layerCount;
                    // 相邻几颗共享一部分偏移，保留两端覆盖，中间形成疏密变化。
                    float group = SwarmHash01(seed + layer,column / 3,9) * 2f - 1f;
                    float offset = group * 0.85f + (SwarmHash01(seed,index,10) - 0.5f) * 0.9f;
                    if (column > 0 && column < layerCount - 1) cell = Mathf.Clamp01(cell + rain.scatter * offset / layerCount);
                    float x = Mathf.Lerp(0.5f - rain.halfWidth,0.5f + rain.halfWidth,cell); // 给视野扩到 90° 和相机后拉留出两侧余量
                    float depth = Mathf.Lerp(depthRange.x,depthRange.y,SwarmHash01(seed,index,1));
                    float drift = (x - 0.5f) * (top - bottom) * Mathf.Lerp(0.12f,0.24f,SwarmHash01(seed,index,3));
                    phase = rain.scatter * (SwarmHash01(seed,index,11) * 2f - 1f);
                    float fromY = top + phase * 0.12f + rain.heightJitter * Mathf.Lerp(-0.11f,0.11f,SwarmHash01(seed,index,2));
                    float toY = Mathf.Min(fromY - 0.12f,bottom + phase * 0.11f + rain.heightJitter * Mathf.Lerp(-0.13f,0.15f,SwarmHash01(seed,index,7)));
                    cutPosition = startBasis.ProjectViewportPoint(depth,new Vector2(x,fromY),true,Vector2.zero);
                    slot.rainTo = basis.ProjectViewportPoint(depth,new Vector2(x + drift,toY),true,Vector2.zero);
                    if (layer == 0)
                    {
                        // 每颗只取一次地面偏移，起终点同步移动，保留原来的飞行节奏。
                        float dx = (SwarmHash01(seed,index,13) * 2f - 1f) * rain.nearXZJitter.x * depth;
                        float dz = (SwarmHash01(seed,index,17) * 2f - 1f) * rain.nearXZJitter.y * depth;
                        Vector3 shift = groundRight * dx + groundForward * dz;
                        cutPosition += shift;
                        slot.rainTo += shift;
                        depth += Vector3.Dot(shift,basis.forward); // 用平移后的终点深度校正外倾角
                    }
                    // 把起点投到拉镜结束时的终点深度平面，按画面中的实际落差限制外倾。
                    Vector3 viewOffset = cutPosition - basis.origin;
                    if (!basis.ortho) viewOffset *= depth / Mathf.Max(Vector3.Dot(viewOffset,basis.forward),0.01f);
                    Vector3 travel = slot.rainTo - (basis.origin + viewOffset);
                    float halfHeight = basis.ortho ? basis.orthoSize : depth * Mathf.Tan(basis.fov * 0.5f * Mathf.Deg2Rad);
                    float side = Vector3.Dot(viewOffset,basis.right) / Mathf.Max(halfHeight * basis.aspect,0.001f);
                    float tilt = rain.maxTilt * Mathf.Clamp01(Mathf.Abs(side) * 1.5f);
                    float maxDrift = Mathf.Max(0f,-Vector3.Dot(travel,basis.up)) * Mathf.Tan(tilt * Mathf.Deg2Rad);
                    float lateral = Vector3.Dot(travel,basis.right);
                    slot.rainTo += basis.right * (Mathf.Clamp(lateral,-maxDrift,maxDrift) - lateral);
                }
                float lead = Mathf.Lerp(rain.lead.x,rain.lead.y,SwarmHash01(seed,index,4));
                slot.rainStartTime = start - lead;
                slot.rainEndTime = end;
                slot.rainInitialSpeed = Mathf.Lerp(rain.initialSpeed.x,rain.initialSpeed.y,SwarmHash01(seed,index,8));
                slot.rainInitialSpeed = ultra ? rain.ultraSpeed : Mathf.Clamp(slot.rainInitialSpeed - phase * 0.45f,0.05f,1.9f);
                float cutU = lead / (end - start + lead);
                float cutProgress = cutU * Mathf.Lerp(slot.rainInitialSpeed,1f,cutU);
                slot.rainFrom = Vector3.LerpUnclamped(slot.rainTo,cutPosition,1f / (1f - cutProgress)); // 反推切镜前的轨迹，首帧火头落在指定位置
                if (ultra) slot.root.localRotation = Quaternion.LookRotation(slot.rainFrom - slot.rainTo,Vector3.forward);
                else slot.root.rotation = Quaternion.LookRotation(slot.rainFrom - slot.rainTo,basis.forward); // 局部 -Z 指向飞行方向
                Vector3 size = slot.baseScale * (scale * (ultra ? 1f : Mathf.Lerp(rain.sizeRange.x,rain.sizeRange.y,SwarmHash01(seed,index,5))));
                size.z *= settings.stretch * (ultra ? 1f : 1f + rain.scatter * Mathf.Lerp(-0.32f,0.32f,SwarmHash01(seed,index,12)));
                slot.root.localScale = close ? size / rain.closeRatio : size; // 抵消父级缩放，保留实际尺寸
                if (layer == 1 || layer == 2)
                {
                    float pathRadius = Mathf.Max(Vector3.Distance(cutPosition,startBasis.origin),Vector3.Distance(slot.rainTo,startBasis.origin));
                    float shell = slot.bowShock != null ? slot.bowShock.shellLength * size.z * 1.32f + slot.bowShock.outerRadius * size.x * 1.5f : 0f;
                    if (layer == 1) midExtent = Mathf.Max(midExtent,pathRadius + shell);
                    else farExtent = Mathf.Max(farExtent,pathRadius + shell);
                }
                if (slot.rainSmoke != null)
                {
                    var main = slot.rainSmoke.main;
                    main.startSizeMultiplier = slot.rainSmokeSize * rain.smokeWidth;
                    main.startLifetimeMultiplier = slot.rainSmokeLife * rain.smokeLifetime;
                    var em = slot.rainSmoke.emission;
                    float flight = slot.rainEndTime - slot.rainStartTime;
                    float distance = Vector3.Distance(slot.rainFrom,slot.rainTo);
                    float distanceBudget = Mathf.Max(slot.rainSmoke.main.maxParticles - em.rateOverTimeMultiplier * flight,1f);
                    em.rateOverDistanceMultiplier = Mathf.Min(slot.rainSmokeDistanceRate,distanceBudget / Mathf.Max(distance,1f)); // 把有限粒子分到完整轨迹，给老粒子留出变灰的时间。
                }
            }
        }
        if (rainMid != null || rainFar != null)
        {
            float midScale = 1f, farScale = 1f;
            if (!basis.ortho && giantMeteor != null && giantMeteor.enabled && giantMeteor.stage2OverrideEnabled)
            {
                var meteor = ResolveGiantMeteor();
                if (meteor != null)
                {
                    // 用最大张角估算巨型陨石近端，给不规则表面留余量。整层等比前移，屏幕投影不变。
                    float angle = Mathf.Clamp(giantMeteor.stage2AngularRadiusDeg * (1f + Mathf.Max(0f,giantMeteor.stage2ScaleGrowth)),8f,66f);
                    float clearance = meteor.placementDistance * (1f - Mathf.Sin(angle * Mathf.Deg2Rad));
                    float cameraTravel = Mathf.Max(Vector3.Distance(rainCameraStart,rainCameraControl),Vector3.Distance(rainCameraStart,rainCameraEnd));
                    midScale = Mathf.Min(1f,0.8f * clearance / Mathf.Max(1f,midExtent + cameraTravel));
                    farScale = Mathf.Min(1f,0.8f * clearance / Mathf.Max(1f,farExtent + cameraTravel));
                }
            }
            if (rainMid != null) rainMid.localScale = Vector3.one * midScale;
            if (rainFar != null) rainFar.localScale = Vector3.one * farScale;
        }
        stage2RainPrepared = true;
        preparedRainSeed = rain.seed;
    }

    private void ConfigureStage2RainSlot(SwarmSlot slot,int layer)
    {
        if (slot.bowShock != null)
        {
            slot.bowShock.enableLod = true;
            slot.bowShock.forceLodPreview = layer;
            slot.bowShock.shellLength = 17f;
            slot.bowShock.tailFlare = 0.16f;
        }
        if (layer == 0 && slot.fragments != null) slot.fragments.followRainParent = true;
        foreach (ParticleSystem ps in slot.particles)
        {
            if (ps == null) continue;
            var main = ps.main;
            main.prewarm = false;
            if (layer == 0)
            {
                main.scalingMode = ParticleSystemScalingMode.Hierarchy;
                main.customSimulationSpace = slot.root.parent;
                // 第二镜同源烟粒子共用一份材质，第一镜继续使用原材质。
                var smokeRenderer = ps.GetComponent<ParticleSystemRenderer>();
                Material source = smokeRenderer != null ? smokeRenderer.sharedMaterial : null;
                if (source != null && source.HasProperty(FireAgeScaleId))
                {
                    if (!rainSmokeMaterials.TryGetValue(source,out Material shared))
                    {
                        shared = new Material(source) { hideFlags = HideFlags.HideAndDontSave };
                        rainSmokeMaterials.Add(source,shared);
                    }
                    smokeRenderer.sharedMaterial = shared;
                }
                main.simulationSpace = ParticleSystemSimulationSpace.Custom;
            }
            else main.simulationSpace = ParticleSystemSimulationSpace.World;
            int cap = ps == slot.rainSmoke ? (layer == 0 ? 192 : layer == 1 ? 100 : 52) : (layer == 0 ? 24 : layer == 1 ? 14 : 8);
            main.maxParticles = Mathf.Min(main.maxParticles,cap);
            if (ps == slot.rainSmoke)
            {
                slot.rainSmokeSize = main.startSizeMultiplier;
                slot.rainSmokeLife = main.startLifetimeMultiplier;
                slot.rainSmokeDistanceRate = ps.emission.rateOverDistanceMultiplier;
            }
        }
    }

    private static void PreviewStage2RainSmoke(SwarmSlot slot,float u,float progress)
    {
        ParticleSystem smoke = slot.rainSmoke;
        if (smoke == null || !smoke.gameObject.activeInHierarchy) return;

        Vector3 path = slot.rainTo - slot.rainFrom;
        float spacingInPath = 1f / Mathf.Max(path.magnitude * smoke.emission.rateOverDistanceMultiplier,1f);
        int capacity = smoke.main.maxParticles;
        int count = Mathf.Min(capacity,Mathf.FloorToInt(progress / spacingInPath) + 1);
        if (slot.rainPreviewParticles == null) slot.rainPreviewParticles = new ParticleSystem.Particle[capacity];
        smoke.Stop(false,ParticleSystemStopBehavior.StopEmittingAndClear);
        smoke.Emit(count);

        count = smoke.GetParticles(slot.rainPreviewParticles);
        float speed = slot.rainInitialSpeed, flightTime = slot.rainEndTime - slot.rainStartTime;
        for (int i = 0; i < count; i++)
        {
            ParticleSystem.Particle particle = slot.rainPreviewParticles[i];
            float pathProgress = Mathf.Max(0f,progress - i * spacingInPath);
            float previousU = 2f * pathProgress / (speed + Mathf.Sqrt(speed * speed + 4f * (1f - speed) * pathProgress));
            particle.position = slot.rainFrom + path * pathProgress;
            particle.remainingLifetime = particle.startLifetime - Mathf.Max(0f,(u - previousU) * flightTime);
            slot.rainPreviewParticles[i] = particle;
        }
        smoke.SetParticles(slot.rainPreviewParticles,count); // 拖时间轴时按经过的路径补齐，避免只在当前位置出一个烟团。
    }

    private void EvaluateStage2Rain(float timeSec,float start,float end,int firstSlot,int count,ref SwarmLodStats stats)
    {
        if (!stage2RainPrepared || preparedRainSeed != meteorSwarm.Rain.seed)
        {
            if (!TryGetCutPullbackControlPoints(out Camera camera,out rainCameraStart,out rainCameraControl,out rainCameraEnd,out Quaternion startRot,out Quaternion rotation,out float startFov)) return;
            FixedCameraBasis basis = new FixedCameraBasis
            {
                origin = rainCameraEnd, forward = rotation * Vector3.forward, right = rotation * Vector3.right, up = rotation * Vector3.up,
                fov = cameraCutPullback.targetFov, aspect = Mathf.Max(0.1f,camera.aspect), ortho = camera.orthographic,
                orthoSize = camera.orthographicSize, hasCamera = true
            };
            FixedCameraBasis startBasis = basis;
            startBasis.origin = rainCameraStart;
            startBasis.forward = startRot * Vector3.forward;
            startBasis.right = startRot * Vector3.right;
            startBasis.up = startRot * Vector3.up;
            startBasis.fov = startFov;
            rainUltraCamera = camera.transform;
            PrepareStage2Rain(basis,startBasis,firstSlot,start,end);
        }

        // 以相机为中心等比压缩近景，保持投影大小和飞行轨迹，避开大陨石深度。
        float pullback = Mathf.Clamp01((timeSec - start) / Mathf.Max(cameraCutPullback.endTime - start,0.0001f));
        if (cameraCutPullback.motionCurve != null) pullback = Mathf.Clamp01(cameraCutPullback.motionCurve.Evaluate(pullback));
        Vector3 cameraPos = EvaluateQuadraticBezier(rainCameraStart,rainCameraControl,rainCameraEnd,pullback);
        if (rainUltra != null && rainUltraCamera != null) rainUltra.SetPositionAndRotation(rainUltraCamera.position,rainUltraCamera.rotation);
        if (rainMid != null) rainMid.position = cameraPos * (1f - rainMid.localScale.x);
        if (rainFar != null) rainFar.position = cameraPos * (1f - rainFar.localScale.x);
        if (rainForeground != null)
        {
            rainForeground.position = cameraPos * (1f - rainForeground.localScale.x);
            if (rainClose != null) rainClose.position = Vector3.Lerp(cameraPos,rainForeground.position,rainClose.localScale.x);
        }
        bool playing = Application.isPlaying;
        for (int i = firstSlot; i < firstSlot + count; i++)
        {
            SwarmSlot slot = swarmSlots[i];
            float age = timeSec - slot.rainStartTime;
            float u = Mathf.Clamp01(age / Mathf.Max(slot.rainEndTime - slot.rainStartTime,0.05f));
            float progress = u * Mathf.Lerp(slot.rainInitialSpeed,1f,u);
            slot.root.localPosition = Vector3.LerpUnclamped(slot.rainFrom,slot.rainTo,progress);
            bool activated = !slot.root.gameObject.activeSelf;
            if (activated) slot.root.gameObject.SetActive(true);
            if (activated && !playing && slot.bowShock != null && !Mathf.Approximately(meteorSwarm.Rain.brightness,1f))
            {
                // 编辑模式没有运行时速度更新，保留原 LOD 参数并单独调节实例亮度。
                var renderer = slot.bowShock.GetComponent<MeshRenderer>();
                if (renderer != null && renderer.sharedMaterial != null)
                {
                    if (editMpb == null) editMpb = new MaterialPropertyBlock();
                    renderer.GetPropertyBlock(editMpb);
                    editMpb.SetFloat("_DynamicStrength",renderer.sharedMaterial.GetFloat("_DynamicStrength") * meteorSwarm.Rain.brightness);
                    renderer.SetPropertyBlock(editMpb);
                }
            }
            if (slot.particles.Length == 0)
            {
                AccumulateLodStat(ref stats,slot.bowShock);
                continue;
            }
            if (!slot.particlesRefreshedAfterEnable)
            {
                slot.particles = slot.root.GetComponentsInChildren<ParticleSystem>(includeInactive:false);
                slot.particlesRefreshedAfterEnable = true;
            }
            bool restart = activated || !slot.wasVisibleInPlay || age + 0.05f < slot.lastAgeInPlay;
            bool preview = !playing && meteorSwarm.simulateParticlesInEditMode && (restart || Mathf.Abs(age - slot.lastAgeInPlay) >= 0.05f);
            if ((playing && restart) || preview)
            {
                foreach (ParticleSystem ps in slot.particles)
                {
                    if (ps == null || !ps.gameObject.activeInHierarchy) continue;
                    if (ps == slot.rainSmoke) continue;
                    ps.Simulate(Mathf.Min(age,0.45f),withChildren:false,restart:true,fixedTimeStep:false);
                    if (playing) ps.Play(false);
                }
                PreviewStage2RainSmoke(slot,u,progress);
                if (playing && slot.rainSmoke != null && slot.rainSmoke.gameObject.activeInHierarchy) slot.rainSmoke.Play(false);
                slot.lastAgeInPlay = age;
            }
            else if (playing) slot.lastAgeInPlay = age;
            slot.wasVisibleInPlay = true;
            AccumulateLodStat(ref stats,slot.bowShock);
        }
    }

    private void EvaluateMeteorSwarm(float timeSec)
    {
        SwarmLodStats stats = default;
        if (appliedMeteorRoot != null && appliedMeteorRoot.gameObject.activeInHierarchy)
        {
            AccumulateLodStat(ref stats, cachedMainBowShock);
        }

        if (meteorSwarm == null || !meteorSwarm.enabled)
        {
            RestoreMeteorSwarm();
            lastSwarmLodStats = stats;
            return;
        }

        if (!Application.isPlaying && (!previewInEditMode || !meteorSwarm.previewInEditMode))
        {
            RestoreMeteorSwarm();
            lastSwarmLodStats = stats;
            return;
        }

        Transform template = ResolveSwarmTemplate();
        if (template == null)
        {
            RestoreMeteorSwarm();
            lastSwarmLodStats = stats;
            return;
        }

        int count = Mathf.Clamp(meteorSwarm.meteorCount,1,24), rainCount = GetStage2RainCount();
        if (rainCount > 0 && timeSec >= cameraCutPullback.startTime && timeSec < totalDuration)
        {
            EnsureLayeredSwarmPool(template,count,rainCount);
            EvaluateStage2Rain(timeSec,cameraCutPullback.startTime,totalDuration,count,rainCount,ref stats);
            lastSwarmLodStats = stats;
            return;
        }
        if (stage2RainPrepared) HideAllSwarmSlots();

        float start = meteorSwarm.startTime;
        float end = Mathf.Max(meteorSwarm.endTime, start + 0.05f);
        bool inWindow = timeSec >= start && timeSec <= end;

        if (!inWindow)
        {
            HideAllSwarmSlots();
            lastSwarmLodStats = stats;
            return;
        }

        EnsureLayeredSwarmPool(template,count,rainCount);

        FixedCameraBasis basis = ResolveFixedYHSmokeCameraBasis(true);
        float span = end - start;
        float notchRad = Mathf.Clamp(meteorSwarm.topNotchDegrees, 0f, 85f) * Mathf.Deg2Rad;
        float usableArc = Mathf.Max(0.1f, Mathf.PI * 2f - notchRad * 2f);
        float sectorStep = usableArc / count;

        float rMin = Mathf.Max(0.05f, Mathf.Min(meteorSwarm.startRingRadius.x, meteorSwarm.startRingRadius.y));
        float rMax = Mathf.Max(rMin + 0.01f, Mathf.Max(meteorSwarm.startRingRadius.x, meteorSwarm.startRingRadius.y));
        float sMin = Mathf.Max(0.05f, Mathf.Min(meteorSwarm.scaleRange.x, meteorSwarm.scaleRange.y));
        float sMax = Mathf.Max(sMin, Mathf.Max(meteorSwarm.scaleRange.x, meteorSwarm.scaleRange.y));
        float dStartMin = Mathf.Max(10f, Mathf.Min(meteorSwarm.spawnDistanceRange.x, meteorSwarm.spawnDistanceRange.y));
        float dStartMax = Mathf.Max(dStartMin, Mathf.Max(meteorSwarm.spawnDistanceRange.x, meteorSwarm.spawnDistanceRange.y));
        float dEndMin = Mathf.Max(8f, Mathf.Min(meteorSwarm.endDistanceRange.x, meteorSwarm.endDistanceRange.y));
        float dEndMax = Mathf.Max(dEndMin, Mathf.Max(meteorSwarm.endDistanceRange.x, meteorSwarm.endDistanceRange.y));
        float overallScale = Mathf.Max(0.05f, meteorSwarm.overallScale);
        float staggerMax = Mathf.Clamp(meteorSwarm.staggerSpread, 0f, 0.75f);
        float spread = Mathf.Max(0.5f, meteorSwarm.outwardSpread);
        int seed = meteorSwarm.randomSeed;

        for (int i = 0; i < count; i++)
        {
            SwarmSlot slot = swarmSlots[i];
            if (slot == null || slot.root == null) continue;

            float delayNorm = SwarmHash01(seed, i, 0) * staggerMax;
            float localStart = start + delayNorm * span;
            if (timeSec < localStart)
            {
                if (slot.root.gameObject.activeSelf)
                {
                    slot.root.gameObject.SetActive(false);
                }
                slot.wasVisibleInPlay = false;
                slot.lastAgeInPlay = -1f;
                continue;
            }

            float localSpan = Mathf.Max(end - localStart, 0.05f);
            float localU = Mathf.Clamp01((timeSec - localStart) / localSpan);
            float localAgeSec = Mathf.Max(0f, timeSec - localStart);
            float diveT = (meteorSwarm.diveProgressCurve != null && meteorSwarm.diveProgressCurve.length > 0)
                ? Mathf.Clamp01(meteorSwarm.diveProgressCurve.Evaluate(localU))
                : localU;

            // 分层环形均匀分布 + 确定性抖动（0 弧度=正上方 12 点，自动避开顶部主角 YHSmoke）
            float jitter = (SwarmHash01(seed, i, 1) - 0.5f) * 0.70f * sectorStep;
            float theta = notchRad + (i + 0.5f) * sectorStep + jitter;
            float ringR = Mathf.Lerp(rMin, rMax, SwarmHash01(seed, i, 2));

            // 以屏幕中心 (0.5, 0.5) 环绕排布；水平略展宽贴合 16:9 / 21:9 宽银幕云壁构图
            Vector2 dir2D = new Vector2(Mathf.Sin(theta), Mathf.Cos(theta));
            Vector2 startVp = new Vector2(0.5f + dir2D.x * ringR * 1.12f, 0.5f + dir2D.y * ringR);
            Vector2 endVp = new Vector2(
                0.5f + dir2D.x * ringR * 1.12f * spread,
                0.5f + dir2D.y * ringR * spread + meteorSwarm.verticalDrop
            );

            float spawnDist = Mathf.Lerp(dStartMin, dStartMax, SwarmHash01(seed, i, 3));
            float endDist = Mathf.Lerp(dEndMin, dEndMax, SwarmHash01(seed, i, 4));
            if (endDist > spawnDist - 5f) endDist = Mathf.Max(8f, spawnDist - 10f);

            Vector3 startPos = basis.ProjectViewportPoint(spawnDist, startVp, true, Vector2.zero);
            Vector3 endPos = basis.ProjectViewportPoint(endDist, endVp, true, Vector2.zero);

            // 严格世界空间 3D 直线推进（绝不拐弯）
            Vector3 targetPos = Vector3.Lerp(startPos, endPos, diveT);
            float randScale = Mathf.Lerp(sMin, sMax, SwarmHash01(seed, i, 5));

            slot.root.position = targetPos;
            slot.root.localScale = slot.baseScale * (overallScale * randScale);

            if (meteorSwarm.alignMeteorForward)
            {
                Vector3 tailDir = startPos - endPos;
                if (tailDir.sqrMagnitude < 0.0001f) tailDir = targetPos - basis.origin;
                if (tailDir.sqrMagnitude < 0.0001f) tailDir = basis.forward;
                tailDir.Normalize();
                Vector3 upRef = Vector3.Cross(tailDir, basis.right).sqrMagnitude > 0.001f ? basis.up : Vector3.forward;
                slot.root.rotation = Quaternion.LookRotation(tailDir, upRef);
            }

            if (slot.rockVisual != null && meteorSwarm.rockSpinSpeed.sqrMagnitude > 0.0001f)
            {
                float spinDir = (i % 2 == 0) ? 1f : -1f;
                slot.rockVisual.localRotation = slot.savedRockLocalRot * Quaternion.Euler(meteorSwarm.rockSpinSpeed * (localAgeSec * spinDir));
            }

            if (Application.isPlaying)
            {
                bool restarted = !slot.wasVisibleInPlay || localAgeSec + 0.05f < slot.lastAgeInPlay;
                if (!slot.root.gameObject.activeSelf)
                {
                    slot.root.gameObject.SetActive(true);
                }
                if (!slot.particlesRefreshedAfterEnable)
                {
                    slot.particles = slot.root.GetComponentsInChildren<ParticleSystem>(includeInactive: true);
                    slot.particlesRefreshedAfterEnable = true;
                }
                if (slot.bowShock != null) slot.bowShock.RefreshLodNow();
                if (slot.fragments != null) slot.fragments.RefreshLodNow();
                if (restarted && slot.particles != null)
                {
                    for (int p = 0; p < slot.particles.Length; p++)
                    {
                        ParticleSystem ps = slot.particles[p];
                        if (ps == null) continue;
                        ps.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
                        ps.Play(false);
                    }
                }
                slot.wasVisibleInPlay = true;
                slot.lastAgeInPlay = localAgeSec;
            }
            else
            {
                if (!slot.root.gameObject.activeSelf)
                {
                    slot.root.gameObject.SetActive(true);
                }
                if (!slot.particlesRefreshedAfterEnable)
                {
                    slot.particles = slot.root.GetComponentsInChildren<ParticleSystem>(includeInactive: true);
                    slot.particlesRefreshedAfterEnable = true;
                }
                if (slot.bowShock != null) slot.bowShock.RefreshLodNow();
                if (slot.fragments != null) slot.fragments.RefreshLodNow();
                if (meteorSwarm.simulateParticlesInEditMode && slot.particles != null)
                {
                    for (int p = 0; p < slot.particles.Length; p++)
                    {
                        ParticleSystem ps = slot.particles[p];
                        if (ps == null) continue;
                        ps.Simulate(localAgeSec, withChildren: false, restart: true, fixedTimeStep: false);
                    }
                }
            }

            AccumulateLodStat(ref stats, slot.bowShock);
        }

        lastSwarmLodStats = stats;
    }

    public bool AlignYHSmokeToDefault()
    {
        if (yhSmokeTrack == null) yhSmokeTrack = new YHSmokeTrack();
        float targetStart = 1.55f;
        float targetEnd = Mathf.Max(
            4.87f,
            meteorEmergence != null ? meteorEmergence.endTime : 4.87f,
            targetStart + 0.5f);
        yhSmokeTrack.startTime = targetStart;
        yhSmokeTrack.endTime = targetEnd;
        if (totalDuration < yhSmokeTrack.endTime)
        {
            totalDuration = yhSmokeTrack.endTime;
        }
        return true;
    }

    public bool AlignMeteorTrackToExplosion()
    {
        if (meteorEmergence == null) meteorEmergence = new MeteorEmergenceTrack();
        float baseStart = stageCutTime > 0.05f ? stageCutTime : 1.18f;
        meteorEmergence.startTime = baseStart;
        meteorEmergence.endTime = Mathf.Max(totalDuration, baseStart + 4.02f);
        if (totalDuration < meteorEmergence.endTime)
        {
            totalDuration = meteorEmergence.endTime;
        }
        return true;
    }

    public CloudEyeScreenSpaceMeteor ResolveGiantMeteor()
    {
        if (giantMeteor != null && giantMeteor.targetMeteor != null)
        {
            return giantMeteor.targetMeteor;
        }

        if (cachedFallbackGiantMeteor != null)
        {
            return cachedFallbackGiantMeteor;
        }

        if (!searchedFallbackGiantMeteor || !Application.isPlaying)
        {
            Scene sc = gameObject.scene;
            if (sc.IsValid())
            {
                GameObject[] roots = sc.GetRootGameObjects();
                for (int i = 0; i < roots.Length; i++)
                {
                    GameObject root = roots[i];
                    if (root == null || root.name != "陨石") continue;
                    if (root.GetComponent<ParticleSystem>() != null) continue;
                    CloudEyeScreenSpaceMeteor comp = root.GetComponent<CloudEyeScreenSpaceMeteor>();
                    if (comp != null)
                    {
                        cachedFallbackGiantMeteor = comp;
                        searchedFallbackGiantMeteor = true;
                        break;
                    }
                }
            }
            if (Application.isPlaying)
            {
                searchedFallbackGiantMeteor = true;
            }
        }
        return cachedFallbackGiantMeteor;
    }

    public void RestoreGiantMeteor()
    {
        if (appliedGiantMeteor != null)
        {
            appliedGiantMeteor.ClearTimelineControl(this);
            appliedGiantMeteor = null;
        }
    }

    private void EvaluateGiantMeteor(float timeSec)
    {
        if (giantMeteor == null || !giantMeteor.enabled)
        {
            RestoreGiantMeteor();
            return;
        }

        if (!Application.isPlaying && (!previewInEditMode || !giantMeteor.previewInEditMode))
        {
            RestoreGiantMeteor();
            return;
        }

        CloudEyeScreenSpaceMeteor meteor = ResolveGiantMeteor();
        if (meteor == null)
        {
            RestoreGiantMeteor();
            return;
        }

        if (appliedGiantMeteor != null && !ReferenceEquals(appliedGiantMeteor, meteor))
        {
            appliedGiantMeteor.ClearTimelineControl(this);
        }
        appliedGiantMeteor = meteor;

        float start = giantMeteor.startTime;
        float end = Mathf.Max(giantMeteor.endTime, start + 0.05f);
        bool inWindow = timeSec >= start && timeSec <= end;

        if (!inWindow)
        {
            if (giantMeteor.hideOutsideWindow)
            {
                meteor.SetTimelineControl(this, new CloudEyeScreenSpaceMeteor.TimelineControlState
                {
                    active = true,
                    visible = false,
                    screenRatioMultiplier = 1f,
                    viewportOffsetDelta = Vector2.zero
                });
            }
            else
            {
                RestoreGiantMeteor();
            }
            ApplyStage2OuterSkirtSpreadOverride(timeSec);
            return;
        }

        float span = end - start;
        float u = Mathf.Clamp01((timeSec - start) / span);
        float scaleMul = giantMeteor.scaleMultiplierCurve != null
            ? Mathf.Max(0.01f, giantMeteor.scaleMultiplierCurve.Evaluate(u))
            : 1f;

        bool useStage2 = false;
        Vector3 stage2Dir = Vector3.up;
        float stage2HalfAngle = 46f;
        Vector3 stage2HorizFwd = Vector3.forward;
        if (giantMeteor.stage2OverrideEnabled)
        {
            float switchTime = (giantMeteor.stage2SyncWithCameraCut && cameraCutPullback != null && cameraCutPullback.enabled)
                ? cameraCutPullback.startTime
                : giantMeteor.stage2SwitchTime;
            if (timeSec >= switchTime - 0.0001f)
            {
                useStage2 = true;
                float s2End = Mathf.Max(end, cameraCutPullback != null ? cameraCutPullback.endTime : end, switchTime + 0.1f);
                float s2U = Mathf.Clamp01((timeSec - switchTime) / Mathf.Max(s2End - switchTime, 0.0001f));
                // 柔和压境曲线（前中段稳沉压下）
                float pressEased = 1f - (1f - s2U) * (1f - s2U);

                // 取出切场后纯净的世界水平前向（不受相机震荡或甩镜顿挫影响，陨石稳稳钉在天空云洞里）
                Vector3 horizFwd = Vector3.forward;
                if (TryGetCutPullbackControlPoints(
                        out _,
                        out _,
                        out _,
                        out _,
                        out Quaternion cutStartRot,
                        out _,
                        out _))
                {
                    Vector3 f = cutStartRot * Vector3.forward;
                    f.y = 0f;
                    if (f.sqrMagnitude > 1e-4f) horizFwd = f.normalized;
                }
                else
                {
                    Camera cam = ResolveRecoilCamera();
                    if (cam != null)
                    {
                        Vector3 f = cam.transform.forward;
                        f.y = 0f;
                        if (f.sqrMagnitude < 1e-4f)
                        {
                            f = -cam.transform.up;
                            f.y = 0f;
                        }
                        if (f.sqrMagnitude > 1e-4f) horizFwd = f.normalized;
                    }
                }

                if (Mathf.Abs(giantMeteor.stage2YawOffsetDeg) > 1e-3f)
                {
                    horizFwd = (Quaternion.AngleAxis(giantMeteor.stage2YawOffsetDeg, Vector3.up) * horizFwd).normalized;
                }

                stage2HorizFwd = horizFwd;
                // 云洞圆心方向由 stage2ElevationDeg 决定；陨石球心在其正上方额外抬升 stage2LiftDegrees（实现“陨石在云洞上方往下压”）
                float holeElevDeg = Mathf.Clamp(giantMeteor.stage2ElevationDeg, 10f, 125f);
                float holeElevRad = holeElevDeg * Mathf.Deg2Rad;
                Vector3 holeCenterDir = (horizFwd * Mathf.Cos(holeElevRad) + Vector3.up * Mathf.Sin(holeElevRad)).normalized;
                float elevDeg = Mathf.Clamp(giantMeteor.stage2ElevationDeg + giantMeteor.stage2LiftDegrees - giantMeteor.stage2DescentDegrees * pressEased, 5f, 130f);
                float elevRad = elevDeg * Mathf.Deg2Rad;
                stage2Dir = (horizFwd * Mathf.Cos(elevRad) + Vector3.up * Mathf.Sin(elevRad)).normalized;
                stage2HalfAngle = Mathf.Clamp(giantMeteor.stage2AngularRadiusDeg * (1f + giantMeteor.stage2ScaleGrowth * pressEased), 8f, 66f);

                // 同步叠加切场后独立的超级风暴漩涡云扩环/前移/压低覆写（仅 >= 3.05s 生效，绝不动前半段与全局资产）
                if (giantMeteor.stage2StormCloudOverride)
                {
                    CloudExerRendererFeatureV3.SuperstormCinematicPulse pulse = CloudExerRendererFeatureV3.ActiveSuperstormPulse;
                    if (!pulse.active)
                    {
                        pulse = new CloudExerRendererFeatureV3.SuperstormCinematicPulse
                        {
                            active = true,
                            eyeOpenAmount = 1f,
                            eyeRadiusBoost = meteorEmergence != null ? meteorEmergence.eyeRadiusBoost : 0.14f,
                            glowIntensityAdd = meteorEmergence != null ? meteorEmergence.glowIntensityAdd : 26f,
                            glowColorBlend = 1f,
                            breachGlowColor = meteorEmergence != null ? meteorEmergence.breachGlowColor : new Color(1.00f, 0.42f, 0.08f, 1f),
                            breachCoreColor = meteorEmergence != null ? meteorEmergence.breachCoreColor : new Color(1.00f, 0.90f, 0.62f, 1f)
                        };
                    }
                    pulse.radiusMultiplier = Mathf.Clamp(giantMeteor.stage2StormRadiusMultiplier, 0.3f, 3.2f);
                    pulse.eyeRadiusBoost += giantMeteor.stage2StormEyeRadiusBoost;
                    if (giantMeteor.stage2AlignStormToMeteor)
                    {
                        Camera alignCam = ResolveRecoilCamera();
                        Vector3 alignOrigin = alignCam != null ? alignCam.transform.position : transform.position;
                        pulse.alignCenterToSkyDir = true;
                        pulse.alignOriginWS = alignOrigin;
                        pulse.alignSkyDir = holeCenterDir;
                        pulse.centerOffsetXZ = new Vector2(stage2HorizFwd.x, stage2HorizFwd.z) * giantMeteor.stage2StormAlignOffsetForward;
                    }
                    else
                    {
                        pulse.alignCenterToSkyDir = false;
                        pulse.centerOffsetXZ = new Vector2(stage2HorizFwd.x, stage2HorizFwd.z) * giantMeteor.stage2StormCenterForwardOffset;
                    }
                    pulse.bottomHeightOffset = giantMeteor.stage2StormBottomHeightOffset;
                    pulse.funnelDroopAdd = giantMeteor.stage2StormFunnelDroopAdd;
                    pulse.glowIntensityAdd += giantMeteor.stage2StormGlowBoost;
                    cloudEyePulseActive = true;
                    CloudExerRendererFeatureV3.SetSuperstormPulse(this, pulse);
                }
            }
        }

        bool useFrontCloudOcc = useStage2 && giantMeteor.stage2UseStormFrontCloudOcclusion;
        bool pureSolid = useStage2 && !useFrontCloudOcc && giantMeteor.stage2PureSolidEntity;
        Vector2 frontDirXZ = new Vector2(stage2HorizFwd.x, stage2HorizFwd.z);
        if (frontDirXZ.sqrMagnitude > 1e-4f) frontDirXZ.Normalize();
        else frontDirXZ = Vector2.up;
        meteor.SetTimelineControl(this, new CloudEyeScreenSpaceMeteor.TimelineControlState
        {
            active = true,
            visible = true,
            screenRatioMultiplier = useStage2 ? 1f : scaleMul,
            viewportOffsetDelta = giantMeteor.viewportOffsetDelta,
            useStage2Override = useStage2,
            stage2SkyDirection = stage2Dir,
            stage2AngularRadiusDeg = stage2HalfAngle,
            stage2OverrideCloudComposite = useFrontCloudOcc || pureSolid || giantMeteor.stage2OverrideCloudComposite,
            stage2CloudOcclusion = useFrontCloudOcc ? giantMeteor.stage2FrontCloudStrength : (pureSolid ? 0f : giantMeteor.stage2CloudOcclusion),
            stage2GlowWrap = useFrontCloudOcc ? giantMeteor.stage2FrontCloudGlowWrap : (pureSolid ? 0f : giantMeteor.stage2GlowWrap),
            stage2AerialHaze = useFrontCloudOcc ? 0f : (pureSolid ? 0f : giantMeteor.stage2AerialHaze),
            stage2FrontOnlyOcclusion = useFrontCloudOcc,
            stage2FrontPlaneDirXZ = frontDirXZ,
            stage2FrontCutoffRatio = giantMeteor.stage2FrontCloudCutoff,
            stage2FrontFeatherRatio = 0.24f
        });
        ApplyStage2OuterSkirtSpreadOverride(timeSec);
    }

    private void ApplyStage2OuterSkirtSpreadOverride(float timeSec)
    {
        if (giantMeteor == null)
        {
            return;
        }

        float switchTime = (giantMeteor.stage2SyncWithCameraCut && cameraCutPullback != null && cameraCutPullback.enabled)
            ? cameraCutPullback.startTime
            : giantMeteor.stage2SwitchTime;
        bool applyStage1SkipNormal = giantMeteor.stage1SkipNormalClouds
            && timeSec < switchTime - 0.0001f;
        bool applySeamless = giantMeteor.stage2OverrideEnabled
            && giantMeteor.stage2SeamlessCloudMerge
            && timeSec >= switchTime - 0.0001f;
        bool applySkirtSpread = giantMeteor.stage2OverrideOuterSkirtSpread
            && timeSec >= giantMeteor.stage2OuterSkirtSpreadTime - 0.0001f;

        if (!applyStage1SkipNormal && !applySeamless && !applySkirtSpread)
        {
            return;
        }

        CloudExerRendererFeatureV3.SuperstormCinematicPulse pulse = CloudExerRendererFeatureV3.ActiveSuperstormPulse;
        pulse.active = true;
        pulse.skipNormalClouds = applyStage1SkipNormal;
        if (applySeamless)
        {
            pulse.stage2SeamlessBlend = 1f;
            pulse.stage2EdgeErosion = Mathf.Clamp(giantMeteor.stage2EdgeErosionStrength, 0f, 1.6f);
            pulse.stage2HeightMerge = Mathf.Clamp01(giantMeteor.stage2HeightMergeStrength);
        }
        if (applySkirtSpread)
        {
            pulse.overrideOuterSkirtSpread = true;
            pulse.outerSkirtSpread = Mathf.Clamp(giantMeteor.stage2StormOuterSkirtSpread, 0f, 1.5f);
        }
        cloudEyePulseActive = true;
        CloudExerRendererFeatureV3.SetSuperstormPulse(this, pulse);
    }

    public bool AlignGiantMeteorAfterExplosion()
    {
        if (giantMeteor == null) giantMeteor = new GiantMeteorTrack();
        if (cameraBumpySway == null) cameraBumpySway = new CameraBumpySwayTrack();
        float explosionTime = stageCutTime > 0.05f
            ? stageCutTime
            : (meteorEmergence != null ? meteorEmergence.startTime : 1.18f);
        float start = Mathf.Round((explosionTime + 0.16f) * 100f) * 0.01f;
        float end = Mathf.Max(totalDuration, meteorEmergence != null ? meteorEmergence.endTime : 5.07f, start + 1.0f);
        giantMeteor.startTime = start;
        giantMeteor.endTime = end;
        return true;
    }

    private static void ApplyTrackToMaterial(Material mat, LayerTrack track, float val, ref float lastVal, ref float lastFadeOut)
    {
        switch (track.kind)
        {
            case LayerKind.ChargeFlash:
            {
                float c = Mathf.Max(0f, val);
                if (!Mathf.Approximately(c, lastVal))
                {
                    mat.SetFloat(IdCharge, c);
                    lastVal = c;
                }
                break;
            }

            case LayerKind.OuterPurpleMist:
            {
                float p = Mathf.Clamp01(val);
                if (!Mathf.Approximately(p, lastVal))
                {
                    mat.SetFloat(IdBurstProgress, p);
                    lastVal = p;
                }
                break;
            }

            case LayerKind.HollowStarImplosion:
            case LayerKind.BurstLightBeams:
            {
                float p = Mathf.Clamp01(val);
                if (!Mathf.Approximately(p, lastVal))
                {
                    mat.SetFloat(IdProgress, p);
                    lastVal = p;
                }
                if (track.overrideEndFadeOut > 0f && !Mathf.Approximately(track.overrideEndFadeOut, lastFadeOut))
                {
                    mat.SetFloat(IdEndFadeOut, track.overrideEndFadeOut);
                    lastFadeOut = track.overrideEndFadeOut;
                }
                break;
            }

            case LayerKind.BurstShockwaveRing:
            case LayerKind.BurstImplosionParticles:
            case LayerKind.BurstRedSquareParticles:
            case LayerKind.BurstEnergyCrackles:
            case LayerKind.BurstBlackVoidBlast:
            case LayerKind.BurstChromaticStreaks:
            {
                float p = Mathf.Clamp01(val);
                if (!Mathf.Approximately(p, lastVal))
                {
                    mat.SetFloat(IdProgress, p);
                    lastVal = p;
                }
                break;
            }

            case LayerKind.VortexSuctionFog:
            {
                float f = Mathf.Max(0f, val);
                if (!Mathf.Approximately(f, lastVal))
                {
                    mat.SetFloat(IdTimelineFade, f);
                    lastVal = f;
                }
                break;
            }
        }
    }

    private static void ApplyTrackToBlock(MaterialPropertyBlock mpb, LayerTrack track, float val)
    {
        switch (track.kind)
        {
            case LayerKind.ChargeFlash:
                mpb.SetFloat(IdCharge, Mathf.Max(0f, val));
                break;

            case LayerKind.OuterPurpleMist:
                mpb.SetFloat(IdBurstProgress, Mathf.Clamp01(val));
                break;

            case LayerKind.HollowStarImplosion:
            case LayerKind.BurstLightBeams:
                mpb.SetFloat(IdProgress, Mathf.Clamp01(val));
                if (track.overrideEndFadeOut > 0f) mpb.SetFloat(IdEndFadeOut, track.overrideEndFadeOut);
                break;

            case LayerKind.BurstShockwaveRing:
            case LayerKind.BurstImplosionParticles:
            case LayerKind.BurstRedSquareParticles:
            case LayerKind.BurstEnergyCrackles:
            case LayerKind.BurstBlackVoidBlast:
            case LayerKind.BurstChromaticStreaks:
                mpb.SetFloat(IdProgress, Mathf.Clamp01(val));
                break;

            case LayerKind.VortexSuctionFog:
                mpb.SetFloat(IdTimelineFade, Mathf.Max(0f, val));
                break;
        }
    }

    private void PrepareRuntimeMaterials()
    {
        int count = tracks != null ? tracks.Count : 0;
        cachedRenderers = new Renderer[count];
        trackRuntimeMats = new Material[count];
        cachedTrackValue = new float[count];
        cachedEndFadeOut = new float[count];

        for (int i = 0; i < count; i++)
        {
            cachedTrackValue[i] = float.NaN;
            cachedEndFadeOut[i] = -1f;
            LayerTrack track = tracks[i];
            if (track != null && track.targetRenderer != null)
            {
                CacheTrackRuntimeMaterial(i, track.targetRenderer);
            }
        }
    }

    private void InvalidateCachedTrackValues()
    {
        if (cachedTrackValue == null) return;
        for (int i = 0; i < cachedTrackValue.Length; i++)
        {
            cachedTrackValue[i] = float.NaN;
            cachedEndFadeOut[i] = -1f;
        }
    }

    private Material CacheTrackRuntimeMaterial(int index, Renderer r)
    {
        Material mat = GetOrCreateRuntimeMaterial(r);
        cachedRenderers[index] = r;
        trackRuntimeMats[index] = mat;
        cachedTrackValue[index] = float.NaN;
        cachedEndFadeOut[index] = -1f;
        return mat;
    }

    private Material GetOrCreateRuntimeMaterial(Renderer r)
    {
        if (runtimeMaterials.TryGetValue(r, out Material existing) && existing != null)
        {
            return existing;
        }

        Material src = r.sharedMaterial;
        if (src == null) return null;

        originalSharedMaterials[r] = src;
        Material inst = new Material(src)
        {
            name = src.name + " (SRP_RuntimeInstance)"
        };
        r.SetPropertyBlock(null);
        r.sharedMaterial = inst;
        runtimeMaterials[r] = inst;
        return inst;
    }

    private void CleanupRuntimeMaterials()
    {
        foreach (var kv in originalSharedMaterials)
        {
            if (kv.Key != null && kv.Value != null)
            {
                kv.Key.sharedMaterial = kv.Value;
            }
        }
        originalSharedMaterials.Clear();

        foreach (var kv in runtimeMaterials)
        {
            if (kv.Value != null)
            {
                if (Application.isPlaying) Destroy(kv.Value);
                else DestroyImmediate(kv.Value);
            }
        }
        runtimeMaterials.Clear();
        cachedRenderers = null;
        trackRuntimeMats = null;
        cachedTrackValue = null;
        cachedEndFadeOut = null;
    }

    private void ClearEditModeBlocks()
    {
        if (tracks == null) return;
        for (int i = 0; i < tracks.Count; i++)
        {
            var r = tracks[i]?.targetRenderer;
            if (r != null) r.SetPropertyBlock(null);
        }
    }

    private void RestoreAllRenderersVisible()
    {
        if (tracks == null) return;
        for (int i = 0; i < tracks.Count; i++)
        {
            var r = tracks[i]?.targetRenderer;
            if (r != null) r.enabled = true;
        }
    }

    /// <summary>
    /// 按星铁大招“蓄力汇入 -> 星芒急刹收束 -> 满爆扩散 -> 丝滑收尾”节奏生成默认 8 轨配置。
    /// </summary>
    public void BuildDefaultTracks()
    {
        totalDuration = 2.4f;
        tracks = new List<LayerTrack>
        {
            new LayerTrack
            {
                label = "1. 中心蓄力闪光 (ChargeFlash)",
                kind = LayerKind.ChargeFlash,
                startTime = 0.00f,
                endTime = 1.56f,
                hideOutsideWindow = true,
                valueCurve = new AnimationCurve(
                    new Keyframe(0.00f, 0.00f),
                    new Keyframe(0.38f, 0.72f),
                    new Keyframe(0.47f, 1.38f),
                    new Keyframe(0.68f, 1.15f),
                    new Keyframe(1.00f, 0.00f)
                )
            },
            new LayerTrack
            {
                label = "2. 多股白色流光粒子吸入 (ImplosionParticles)",
                kind = LayerKind.BurstImplosionParticles,
                startTime = 0.00f,
                endTime = 0.86f,
                hideOutsideWindow = true,
                valueCurve = new AnimationCurve(
                    new Keyframe(0.00f, 0.00f, 0.4f, 0.4f),
                    new Keyframe(0.75f, 0.68f, 1.1f, 1.1f),
                    new Keyframe(1.00f, 1.00f, 1.6f, 1.6f)
                )
            },
            new LayerTrack
            {
                label = "3. 红色渐变方片碎粉湮灭 (RedSquareParticles)",
                kind = LayerKind.BurstRedSquareParticles,
                startTime = 0.00f,
                endTime = 0.88f,
                hideOutsideWindow = true,
                valueCurve = new AnimationCurve(
                    new Keyframe(0.00f, 0.00f, 0.5f, 0.5f),
                    new Keyframe(0.76f, 0.72f, 1.0f, 1.0f),
                    new Keyframe(1.00f, 1.00f, 1.5f, 1.5f)
                )
            },
            new LayerTrack
            {
                label = "4. 能量暴乱杂线电弧 (EnergyCrackles)",
                kind = LayerKind.BurstEnergyCrackles,
                startTime = 0.00f,
                endTime = 0.90f,
                hideOutsideWindow = true,
                valueCurve = AnimationCurve.Linear(0f, 0f, 1f, 1f)
            },
            new LayerTrack
            {
                label = "5. 镂空星芒急刹收束 (HollowStarImplosion)",
                kind = LayerKind.HollowStarImplosion,
                startTime = 0.73f,
                endTime = 1.97f,
                hideOutsideWindow = true,
                overrideEndFadeOut = 0.18f,
                valueCurve = new AnimationCurve(
                    new Keyframe(0.00f, 0.00f, 2.2f, 2.2f),
                    new Keyframe(0.28f, 0.78f, 0.35f, 0.35f),
                    new Keyframe(0.78f, 0.82f, 0.15f, 0.15f),
                    new Keyframe(1.00f, 1.00f, 1.0f, 1.0f)
                )
            },
            new LayerTrack
            {
                label = "6. 放射体积光束 6~8束 (LightBeams)",
                kind = LayerKind.BurstLightBeams,
                startTime = 0.70f,
                endTime = 1.61f,
                hideOutsideWindow = true,
                overrideEndFadeOut = 0.24f,
                valueCurve = new AnimationCurve(
                    new Keyframe(0.00f, 0.00f),
                    new Keyframe(0.16f, 0.32f),
                    new Keyframe(0.45f, 0.76f),
                    new Keyframe(0.75f, 0.78f),
                    new Keyframe(1.00f, 1.00f)
                )
            },
            new LayerTrack
            {
                label = "7. 偏心冲击波圆环扩出全屏 (ShockwaveRing)",
                kind = LayerKind.BurstShockwaveRing,
                startTime = 0.99f,
                endTime = 2.40f,
                hideOutsideWindow = true,
                valueCurve = AnimationCurve.Linear(0f, 0f, 1f, 1f)
            },
            new LayerTrack
            {
                label = "8. 外层全屏紫洋红氛围雾 (OuterPurpleMist)",
                kind = LayerKind.OuterPurpleMist,
                startTime = 0.00f,
                endTime = 1.53f,
                hideOutsideWindow = true,
                valueCurve = new AnimationCurve(
                    new Keyframe(0.00f, 0.00f),
                    new Keyframe(0.42f, 0.30f),
                    new Keyframe(0.50f, 1.00f),
                    new Keyframe(0.74f, 0.96f),
                    new Keyframe(1.00f, 0.00f)
                )
            }
        };
    }

    /// <summary>
    /// 自动扫描当前物体及子物体上的 Renderer，按 Shader 名称精准绑定到对应轨道。
    /// </summary>
    public void AutoBindChildren()
    {
        if (tracks == null || tracks.Count == 0) BuildDefaultTracks();

        var renderers = GetComponentsInChildren<Renderer>(includeInactive: true);
        for (int rIdx = 0; rIdx < renderers.Length; rIdx++)
        {
            Renderer r = renderers[rIdx];
            if (r == null || r.sharedMaterial == null || r.sharedMaterial.shader == null) continue;

            string shaderName = r.sharedMaterial.shader.name;
            if (!TryMapShaderToKind(shaderName, out LayerKind kind)) continue;

            bool bound = false;
            for (int tIdx = 0; tIdx < tracks.Count; tIdx++)
            {
                if (tracks[tIdx].kind == kind && tracks[tIdx].targetRenderer == null)
                {
                    tracks[tIdx].targetRenderer = r;
                    bound = true;
                    break;
                }
                if (tracks[tIdx].kind == kind && tracks[tIdx].targetRenderer == r)
                {
                    bound = true;
                    break;
                }
            }

            // 对追加的新层自动在末尾补轨并绑定，绝不动前面已调好的轨道与参数
            if (!bound && (kind == LayerKind.BurstBlackVoidBlast || kind == LayerKind.BurstChromaticStreaks || kind == LayerKind.VortexSuctionFog))
            {
                if (kind == LayerKind.VortexSuctionFog)
                {
                    float end = stageCutTime > 0.05f ? stageCutTime : Mathf.Min(totalDuration, 1.18f);
                    tracks.Add(new LayerTrack
                    {
                        label = "11. 洋红吸入旋涡雾 (fog3)",
                        kind = kind,
                        targetRenderer = r,
                        enabled = true,
                        startTime = 0.00f,
                        endTime = end,
                        hideOutsideWindow = true,
                        valueCurve = new AnimationCurve(
                            new Keyframe(0.00f, 0.00f),
                            new Keyframe(0.18f, 0.85f),
                            new Keyframe(0.62f, 1.00f),
                            new Keyframe(0.88f, 1.08f),
                            new Keyframe(1.00f, 0.00f)
                        )
                    });
                }
                else
                {
                    float baseStart = stageCutTime > 0.001f ? stageCutTime : Mathf.Min(totalDuration, 1.15f);
                    float start = (kind == LayerKind.BurstChromaticStreaks) ? Mathf.Min(totalDuration, baseStart + 0.08f) : baseStart;
                    float end = Mathf.Max(totalDuration, start + 0.70f);
                    tracks.Add(new LayerTrack
                    {
                        label = kind == LayerKind.BurstBlackVoidBlast
                            ? "9. 黑球掏空气体爆炸 (BlackVoidBlast)"
                            : "10. 径向彩色爆发条纹 (ChromaticStreaks)",
                        kind = kind,
                        targetRenderer = r,
                        enabled = true,
                        startTime = start,
                        endTime = end,
                        hideOutsideWindow = true,
                        valueCurve = AnimationCurve.Linear(0f, 0f, 1f, 1f)
                    });
                }
            }
        }

        // 同步自动绑定场景中的 YHSmoke 陨石总节点及其岩体子物体
        if (meteorEmergence == null) meteorEmergence = new MeteorEmergenceTrack();
        if (yhSmokeTrack == null) yhSmokeTrack = new YHSmokeTrack();
        if (yhSmokeTrack.targetRoot == null)
        {
            searchedFallbackMeteorRoot = false;
            cachedFallbackMeteorRoot = null;
            yhSmokeTrack.targetRoot = ResolveYHSmokeRoot();
        }
        if (yhSmokeTrack.targetRoot != null && yhSmokeTrack.rockVisual == null)
        {
            yhSmokeTrack.rockVisual = ResolveYHSmokeRock(yhSmokeTrack.targetRoot);
        }
        if (meteorEmergence.meteorRoot == null && yhSmokeTrack.targetRoot != null)
        {
            meteorEmergence.meteorRoot = yhSmokeTrack.targetRoot;
        }
        if (meteorEmergence.rockVisual == null && yhSmokeTrack.rockVisual != null)
        {
            meteorEmergence.rockVisual = yhSmokeTrack.rockVisual;
        }

        if (giantMeteor == null) giantMeteor = new GiantMeteorTrack();
        if (cameraBumpySway == null) cameraBumpySway = new CameraBumpySwayTrack();
        if (meteorDescentPost == null) meteorDescentPost = new MeteorDescentPostTrack();
        if (meteorSwarm == null) meteorSwarm = new MeteorSwarmTrack();
        if (giantMeteor.targetMeteor == null)
        {
            searchedFallbackGiantMeteor = false;
            cachedFallbackGiantMeteor = null;
            giantMeteor.targetMeteor = ResolveGiantMeteor();
        }
    }

    private static bool TryMapShaderToKind(string shaderName, out LayerKind kind)
    {
        if (shaderName.IndexOf("ChargeFlash", StringComparison.OrdinalIgnoreCase) >= 0) { kind = LayerKind.ChargeFlash; return true; }
        if (shaderName.IndexOf("OuterPurpleMist", StringComparison.OrdinalIgnoreCase) >= 0) { kind = LayerKind.OuterPurpleMist; return true; }
        if (shaderName.IndexOf("HollowStarImplosion", StringComparison.OrdinalIgnoreCase) >= 0) { kind = LayerKind.HollowStarImplosion; return true; }
        if (shaderName.IndexOf("BurstShockwaveRing", StringComparison.OrdinalIgnoreCase) >= 0) { kind = LayerKind.BurstShockwaveRing; return true; }
        if (shaderName.IndexOf("BurstLightBeams", StringComparison.OrdinalIgnoreCase) >= 0) { kind = LayerKind.BurstLightBeams; return true; }
        if (shaderName.IndexOf("BurstImplosionParticles", StringComparison.OrdinalIgnoreCase) >= 0) { kind = LayerKind.BurstImplosionParticles; return true; }
        if (shaderName.IndexOf("BurstRedSquareParticles", StringComparison.OrdinalIgnoreCase) >= 0) { kind = LayerKind.BurstRedSquareParticles; return true; }
        if (shaderName.IndexOf("BurstEnergyCrackles", StringComparison.OrdinalIgnoreCase) >= 0) { kind = LayerKind.BurstEnergyCrackles; return true; }
        if (shaderName.IndexOf("BurstBlackVoidBlast", StringComparison.OrdinalIgnoreCase) >= 0) { kind = LayerKind.BurstBlackVoidBlast; return true; }
        if (shaderName.IndexOf("BurstChromaticStreaks", StringComparison.OrdinalIgnoreCase) >= 0) { kind = LayerKind.BurstChromaticStreaks; return true; }
        if (shaderName.IndexOf("fog3", StringComparison.OrdinalIgnoreCase) >= 0) { kind = LayerKind.VortexSuctionFog; return true; }
        kind = default;
        return false;
    }

#if UNITY_EDITOR
    private bool restoreRecoilAfterSceneSave;
    private bool restoreMeteorAfterSceneSave;
    private bool restoreYHSmokeAfterSceneSave;
    private bool restoreSwarmAfterSceneSave;
    private bool restoreGiantMeteorAfterSceneSave;

    private void RegisterEditorCameraSafetyCallbacks()
    {
        UnregisterEditorCameraSafetyCallbacks();
        AssemblyReloadEvents.beforeAssemblyReload += OnBeforeAssemblyReload;
        EditorApplication.playModeStateChanged += OnPlayModeStateChanged;
        EditorSceneManager.sceneSaving += OnSceneSaving;
        EditorSceneManager.sceneSaved += OnSceneSaved;
    }

    private void UnregisterEditorCameraSafetyCallbacks()
    {
        AssemblyReloadEvents.beforeAssemblyReload -= OnBeforeAssemblyReload;
        EditorApplication.playModeStateChanged -= OnPlayModeStateChanged;
        EditorSceneManager.sceneSaving -= OnSceneSaving;
        EditorSceneManager.sceneSaved -= OnSceneSaved;
    }

    private void OnBeforeAssemblyReload()
    {
        RestoreGiantMeteor();
        RestoreMeteorSwarm();
        RestoreYHSmoke();
        RestoreMeteorEmergence();
        RestoreCameraRecoil();
    }

    private void OnPlayModeStateChanged(PlayModeStateChange state)
    {
        if (state == PlayModeStateChange.ExitingEditMode || state == PlayModeStateChange.ExitingPlayMode)
        {
            RestoreGiantMeteor();
            RestoreMeteorSwarm();
            RestoreYHSmoke();
            RestoreMeteorEmergence();
            RestoreCameraRecoil();
        }
    }

    private void OnSceneSaving(Scene scene, string path)
    {
        restoreRecoilAfterSceneSave = hasAppliedCameraRecoil;
        restoreMeteorAfterSceneSave = cloudEyePulseActive;
        restoreYHSmokeAfterSceneSave = hasAppliedMeteorState;
        restoreSwarmAfterSceneSave = swarmPoolRoot != null;
        restoreGiantMeteorAfterSceneSave = appliedGiantMeteor != null;
        RestoreGiantMeteor();
        RestoreMeteorSwarm();
        RestoreYHSmoke();
        RestoreMeteorEmergence();
        RestoreCameraRecoil();
    }

    private void OnSceneSaved(Scene scene)
    {
        bool shouldReEvalMeteor = restoreMeteorAfterSceneSave;
        bool shouldReEvalYHSmoke = restoreYHSmokeAfterSceneSave;
        bool shouldReEvalSwarm = restoreSwarmAfterSceneSave;
        bool shouldReEvalRecoil = restoreRecoilAfterSceneSave;
        bool shouldReEvalGiant = restoreGiantMeteorAfterSceneSave;
        restoreMeteorAfterSceneSave = false;
        restoreYHSmokeAfterSceneSave = false;
        restoreSwarmAfterSceneSave = false;
        restoreRecoilAfterSceneSave = false;
        restoreGiantMeteorAfterSceneSave = false;

        if (this != null && !Application.isPlaying && isActiveAndEnabled && previewInEditMode)
        {
            if (shouldReEvalMeteor)
            {
                EvaluateMeteorEmergence(currentTime);
            }
            if (shouldReEvalYHSmoke)
            {
                EvaluateYHSmoke(currentTime);
            }
            if (shouldReEvalSwarm)
            {
                EvaluateMeteorSwarm(currentTime);
            }
            if (shouldReEvalRecoil)
            {
                EvaluateCameraRecoil(currentTime);
            }
            if (shouldReEvalGiant)
            {
                EvaluateGiantMeteor(currentTime);
            }
        }
    }

    private void EditorTick()
    {
        if (Application.isPlaying || !isPlayingInEditor || !previewInEditMode) return;

        double now = EditorApplication.timeSinceStartup;
        float dt = Mathf.Clamp((float)(now - lastEditorTime), 0f, 0.05f);
        lastEditorTime = now;

        AdvanceTime(dt * playbackSpeed);
        Evaluate(currentTime);
        SceneView.RepaintAll();
        EditorApplication.QueuePlayerLoopUpdate();
    }
#endif
}
