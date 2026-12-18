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
public sealed partial class BurstSequenceController : MonoBehaviour
{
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

    [SerializeField, HideInInspector] private Stage2RainTrack stage2Rain = new Stage2RainTrack();
    public Stage2RainTrack Stage2Rain
    {
        get
        {
            if (stage2Rain == null) stage2Rain = new Stage2RainTrack();
            if (stage2Rain.impact.nearDistanceRatio <= 0f)
            {
                if (stage2Rain.impact.fallDurationRange.y <= 0f) stage2Rain.impact = Stage2ImpactSettings.Default;
                else stage2Rain.impact.nearDistanceRatio = Stage2ImpactSettings.Default.nearDistanceRatio;
            }
            if (stage2Rain.impact.midDistanceRange.y <= 0f)
            {
                var defaults = Stage2ImpactSettings.Default;
                stage2Rain.impact.midDistanceRange = defaults.midDistanceRange;
                stage2Rain.impact.midFarScale = defaults.midFarScale;
            }
            if (stage2Rain.impact.trailLifeRatio <= 0f)
            {
                var defaults = Stage2ImpactSettings.Default;
                stage2Rain.impact.trailLifeRatio = defaults.trailLifeRatio;
                stage2Rain.impact.trailFireScale = defaults.trailFireScale;
                stage2Rain.impact.trailWidthScale = defaults.trailWidthScale;
            }
            if (stage2Rain.impact.burstDuration <= 0f)
            {
                var defaults = Stage2ImpactSettings.Default;
                stage2Rain.impact.burstEnabled = defaults.burstEnabled;
                stage2Rain.impact.burstRadius = defaults.burstRadius;
                stage2Rain.impact.burstDuration = defaults.burstDuration;
                stage2Rain.impact.burstBrightness = defaults.burstBrightness;
                stage2Rain.impact.burstDebris = defaults.burstDebris;
            }
            if (stage2Rain.impact.burstStyle.domeHeight <= 0f) stage2Rain.impact.burstStyle = ImpactBurstStyle.Default;
            ref var style = ref stage2Rain.impact.burstStyle;
            if (style.groundCrackWidth == 0f && style.groundLavaGlow == 0f)
            {
                style.groundCrackWidth = ImpactBurstStyle.Default.groundCrackWidth;
                style.groundLavaGlow = ImpactBurstStyle.Default.groundLavaGlow;
            }
            if (style.ridgeHeight == 0f && style.ridgeSpread == 0f)
            {
                style.ridgeHeight = ImpactBurstStyle.Default.ridgeHeight;
                style.ridgeSpread = ImpactBurstStyle.Default.ridgeSpread;
            }
            if (style.ridgeScale == 0f && style.ridgeRadius == 0f && style.ridgeTilt == 0f && style.ridgeGlow == 0f)
            {
                var defaults = ImpactBurstStyle.Default;
                style.ridgeScale = defaults.ridgeScale;
                style.ridgeRadius = defaults.ridgeRadius;
                style.ridgeTilt = defaults.ridgeTilt;
                style.ridgeGlow = defaults.ridgeGlow;
            }
            if (style.wave.coolEnd <= 0f) style.wave = ImpactWaveStyle.Default;
            if (style.craterRadius == 0f && style.craterDuration == 0f && style.craterDarkness == 0f && style.craterGlow == 0f)
            {
                var defaults = ImpactBurstStyle.Default;
                style.craterRadius = defaults.craterRadius;
                style.craterDuration = defaults.craterDuration;
                style.craterDarkness = defaults.craterDarkness;
                style.craterGlow = defaults.craterGlow;
            }
            if (stage2Rain.impact.penultimateFace.radiusScale <= 0f) stage2Rain.impact.penultimateFace = CloseFaceSettings.Default;
            if (stage2Rain.impact.lastFace.radiusScale <= 0f) stage2Rain.impact.lastFace = CloseFaceSettings.Default;
            if (stage2Rain.impact.closeFaceRadiusScale <= 0f)
            {
                ref var impact = ref stage2Rain.impact;
                var defaults = Stage2ImpactSettings.Default;
                impact.closeFaceBurstCount = defaults.closeFaceBurstCount;
                impact.closeFaceDistance = defaults.closeFaceDistance;
                impact.closeFaceRadiusScale = defaults.closeFaceRadiusScale;
                if (Mathf.Approximately(impact.burstStyle.domeOpacity,0.58f)) impact.burstStyle.domeOpacity = defaults.burstStyle.domeOpacity;
            }
            if (stage2Rain.impact.burstStyle.violetShape.z <= 0f)
            {
                var defaults = ImpactBurstStyle.Default;
                stage2Rain.impact.burstStyle.violetShape = defaults.violetShape;
                stage2Rain.impact.burstStyle.violetTiming = defaults.violetTiming;
            }
            if (stage2Rain.impact.burstFireScale <= 0f)
            {
                ref var impact = ref stage2Rain.impact;
                var defaults = Stage2ImpactSettings.Default;
                impact.burstFireEnabled = defaults.burstFireEnabled;
                impact.burstViolet = defaults.burstViolet;
                impact.burstFireScale = defaults.burstFireScale;
                impact.burstFireCount = defaults.burstFireCount;
                if (Mathf.Approximately(impact.burstStyle.dissolve,0.23f)) impact.burstStyle.dissolve = defaults.burstStyle.dissolve;
            }
            if (!stage2Rain.burstRadiusMigrated)
            {
                if (Mathf.Approximately(stage2Rain.impact.burstRadius,3.6f)) stage2Rain.impact.burstRadius = Stage2ImpactSettings.Default.burstRadius;
                stage2Rain.burstRadiusMigrated = true;
            }
            if (!stage2Rain.impactDefaultsV2Applied)
            {
                ref var impact = ref stage2Rain.impact;
                bool oldTiming = impact.nearCount == 3 && impact.midCount == 6 && impact.spawnDuration == 2f && impact.startOffset == 0f;
                if (oldTiming || (impact.nearCount == 5 && impact.midCount == 10))
                {
                    impact.nearCount = Stage2ImpactSettings.Default.nearCount;
                    impact.midCount = Stage2ImpactSettings.Default.midCount;
                    if (oldTiming) impact.spawnDuration = 0f;
                }
                stage2Rain.impactDefaultsV2Applied = true;
            }
            if (stage2Rain.settings.midSmokeWidth <= 0f)
            {
                stage2Rain.settings.midSmoke = true;
                stage2Rain.settings.midSmokeWidth = Stage2RainSettings.Default.midSmokeWidth;
            }
            if (stage2Rain.settings.farTintBrightness <= 0f) stage2Rain.settings.farTintBrightness = 1f;
            if (stage2Rain.settings.rainWidthScale <= 0f) stage2Rain.settings.rainWidthScale = 1f;
            if (stage2Rain.settings.foregroundScale <= 0f)
            {
                stage2Rain.settings = meteorSwarm?.Rain ?? Stage2RainSettings.Default;
                stage2Rain.settings.farTintBrightness = stage2Rain.settings.rainWidthScale = 1f;
                stage2Rain.settings.midSmoke = true;
                stage2Rain.settings.midSmokeWidth = Stage2RainSettings.Default.midSmokeWidth;
                if (meteorSwarm != null)
                {
                    stage2Rain.enabled = meteorSwarm.rainAfterCut;
                    stage2Rain.templateOverride = meteorSwarm.templateOverride;
                    stage2Rain.rainSmokeSource = meteorSwarm.rainSmokeSource;
                    stage2Rain.previewInEditMode = meteorSwarm.previewInEditMode;
                    stage2Rain.simulateParticlesInEditMode = meteorSwarm.simulateParticlesInEditMode;
                }
            }
            if (!stage2Rain.impactTrackInitialized)
            {
                // 仅在旧轨道首次拆分时复制时间和预览开关，后续两条轨道各自计时。
                stage2Rain.impactStartTime = stage2Rain.customTiming ? stage2Rain.startTime : cameraCutPullback?.startTime ?? 0f;
                stage2Rain.impactEndTime = stage2Rain.customTiming ? stage2Rain.endTime : totalDuration;
                stage2Rain.impact.enabled &= stage2Rain.enabled;
                stage2Rain.impactPreview = stage2Rain.previewInEditMode;
                stage2Rain.impactSimulate = stage2Rain.simulateParticlesInEditMode;
                stage2Rain.impactTrackInitialized = true;
            }
            return stage2Rain;
        }
    }

    [Header("Post-Explosion Screen-Space Giant Meteor")]
    public GiantMeteorTrack giantMeteor = new GiantMeteorTrack();

    [Header("Meteor Descent Post-Process (URP Reuse Pass 1)")]
    public MeteorDescentPostTrack meteorDescentPost = new MeteorDescentPostTrack();
    public MeteorDescentPostTrack giantMeteorDescentPost = new MeteorDescentPostTrack { enabled = false, startTime = 3.06f, endTime = 4.79f };
    public MeteorDescentPostTrack stage3DescentPost;
    public bool stage3PostCustomTiming;
    [SerializeField, HideInInspector] private bool stage3PostInitialized;

    public void EnsureStage3Post()
    {
        if (stage3PostInitialized && stage3DescentPost != null) return;
        CopyStage3Post();
        stage3DescentPost.enabled = giantMeteor == null || giantMeteor.stage3ReuseDescentPost;
        stage3DescentPost.exposureBoost *= 0.85f;
        stage3DescentPost.warmWashIntensity *= 0.85f;
    }

    public void CopyStage3Post()
    {
        var old = stage3DescentPost;
        var source = giantMeteorDescentPost ?? new MeteorDescentPostTrack();
        stage3DescentPost = JsonUtility.FromJson<MeteorDescentPostTrack>(JsonUtility.ToJson(source)); // 曲线独立，保留第三镜窗口。
        stage3DescentPost.enabled = !stage3PostInitialized || old == null || old.enabled;
        stage3DescentPost.startTime = stage3PostInitialized && old != null ? old.startTime : giantMeteor?.stage3StartTime ?? 0f;
        stage3DescentPost.endTime = stage3PostInitialized && old != null ? old.endTime : giantMeteor?.stage3EndTime ?? totalDuration;
        stage3PostInitialized = true;
    }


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

    //--------------------砸地烟尾--------------------
    private static readonly ParticleSystem.MinMaxCurve ImpactSmokeSizeCurve = new ParticleSystem.MinMaxCurve(7f,new AnimationCurve(
        new Keyframe(0f,0.14f,-0.16f,-0.16f),new Keyframe(0.25f,0.10f,-0.14f,-0.14f),
        new Keyframe(0.60f,0.055f,-0.11f,-0.11f),new Keyframe(1f,0.015f,-0.09f,-0.09f)));
    private static readonly ParticleSystem.MinMaxGradient ImpactSmokeColorGradient = new ParticleSystem.MinMaxGradient(new Gradient
    {
        colorKeys = new[] { new GradientColorKey(Color.white,0f),new GradientColorKey(new Color(0.90f,0.85f,0.82f),0.35f),new GradientColorKey(new Color(0.09f,0.08f,0.08f),1f) },
        alphaKeys = new[] { new GradientAlphaKey(0.95f,0f),new GradientAlphaKey(0.85f,0.18f),new GradientAlphaKey(0.32f,0.55f),new GradientAlphaKey(0f,1f) }
    });

    private struct TrailSample
    {
        public float offset, life, size, angle;
        public float birthTime, spin;
        public Vector3 drift;
        public Color32 color;
        public uint seed;
    }

    private sealed class SwarmSlot
    {
        public Transform root;
        public Transform rockVisual;
        public Quaternion savedRockLocalRot = Quaternion.identity;
        public Vector3 baseScale = Vector3.one;
        public ParticleSystem[] particles;
        public bool drawTrail;
        public int trailIntervals, nextTrailSample;
        public float trailWidth, trailMid;
        public TrailSample[] trailSamples;
        public bool particlesRefreshedAfterEnable;
        public MeteorBowShock bowShock;
        public MeteorSecondaryFragments fragments;
        public bool wasVisibleInPlay;
        public float lastAgeInPlay = -1f;
        public float rainStartTime, rainEndTime, rainInitialSpeed;
        public Vector3 rainFrom, rainTo;
        public bool isImpact, impactHidden;
        public Vector3 rainCutPosition;
        public float smokeWidth;
        public int smokeSeed;
        public float impactGroundY, impactHoldEndTime;
        public Renderer[] bodyRenderers;
        public MeshRenderer burst, burstRidges;
        public float burstSeed, burstScale, fireRadius, ridgeSize;
        public Vector4 closeFaceParams;
        public bool burstFireEmitted;
    }

    private Transform rainImpactGroup, impactPlane;
    private float preparedGroundY;
    private GameObject swarmPoolRoot;
    private bool stage2RainPrepared;
    private float preparedRainStart, preparedRainEnd, preparedImpactStart, preparedImpactEnd;
    private Transform rainForeground, rainClose, rainMid, rainFar;
    private readonly Material[] rainShockMaterials = new Material[3];
    private readonly Dictionary<Material,Material> rainSmokeMaterials = new Dictionary<Material,Material>();
    private static readonly int RainBrightnessId = Shader.PropertyToID("_RainBrightness");
    private static readonly int FireAgeScaleId = Shader.PropertyToID("_FireAgeScale");
    private int rainPoolNear, rainPoolMid;
    private Transform rainPoolSmokeSource;
    public void RefreshStage2Rain() => preparedRainEnd = -1f; // 保留当前激活状态，移出片段时仍须隐藏旧实例
    private Vector3 rainCameraStart, rainCameraControl, rainCameraEnd;
    private int rainPoolFirstSlot, rainPoolCount, preparedRainSeed;
    private Transform swarmPoolTemplateRef, rainPoolTemplateRef;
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
        EnsureStage3Post();
        giantMeteor?.EnsureStage3RainLayers();
        validationPending = false;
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
        if (yhSmokeTrack != null && yhSmokeTrack.templateScale <= 0f) yhSmokeTrack.templateScale = YHSmokeTrack.DefaultTemplateScale;
        Stage2Rain.EnsureImpactBurstNoise();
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
            int rainCount = GetStage2RainCount(out _,out _);
            if (rainCount > 0) EnsureLayeredSwarmPool(GetSwarmCount(),rainCount);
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
        fracturedGround.Dispose();
        ReleaseRidgeResources();
        ClearImpactPostIfActive();
        CleanupStage3Bloom();
        stage3RadialWind.Dispose();
        stage3GroundWave.Dispose();
        stage3BgRain.Dispose();
#if UNITY_EDITOR
        isPlayingInEditor = false;
        EditorApplication.update -= EditorTick;
        if (!Application.isPlaying) RestoreYHSmoke(); // 控制器禁用时也要撤销预览变换，避免保存时丢失还原回调。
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
        fracturedGround.Dispose();
        ReleaseRidgeResources();
        ClearImpactPostIfActive();
        CleanupStage3Bloom();
        stage3RadialWind.Dispose();
        stage3GroundWave.Dispose();
        stage3BgRain.Dispose();
#if UNITY_EDITOR
        UnregisterEditorCameraSafetyCallbacks();
#endif
        RestoreMeteorSwarm();
        CleanupRuntimeMaterials();
    }

    private bool validationPending;
    private void OnValidate()
    {
        RefreshStage2Rain();
        totalDuration = Mathf.Max(totalDuration, 0.2f);
        currentTime = Mathf.Clamp(currentTime, 0f, totalDuration);
        lastEvaluatedTime = float.NaN;
        InvalidateCachedTrackValues();

        validationPending = true; // 场景反序列化期间不能创建粒子或调整层级
    }

    private void ApplyPendingValidation()
    {
        if (!validationPending || !gameObject.scene.isLoaded) return;
        validationPending = false;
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
        ApplyPendingValidation();

        if (isPlayingRuntime)
        {
            AdvanceStage3WindFlow(Time.unscaledDeltaTime);
            AdvanceStage3GroundWaveFlow(Time.unscaledDeltaTime);
            AdvanceStage3BgRainFlow(Time.unscaledDeltaTime);
            AdvanceTime(Time.deltaTime * playbackSpeed);
            Evaluate(currentTime);
        }
        else UpdatePausedStage3Flow(Time.unscaledDeltaTime);
    }

    private void LateUpdate()
    {
        // 支持 Timeline / Animation 在外部直接驱动 currentTime（仅当时间变化时刷新，避免暂停/结束后每帧重复提交）
        if (Application.isPlaying && !isPlayingRuntime && !Mathf.Approximately(currentTime, lastEvaluatedTime))
        {
            Evaluate(currentTime);
        }
        if (Application.isPlaying && stage2RainPrepared) CollectRainFireballs();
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
        if (tracks == null || !gameObject.scene.isLoaded) return;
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
        bool inStage3Window = IsInStage3Window(timeSec);
        if (!inStage3Window)
        {
            stage3Plane = null;
            fracturedGround.HideStage3();
            fracturedGround.SetDetail(giantMeteor == null || giantMeteor.stage3DetailedGround);
            EvaluateMeteorSwarm(timeSec);
        }
        else if (!stage3SwarmSuppressed) HideAllSwarmSlots(giantMeteor.stage3ReuseGround);
        UpdateStage3Atmosphere(inStage3Window && giantMeteor.stage3ReuseGround);
        stage3SwarmSuppressed = inStage3Window;
        bool useGiantMeteorPost = !inStage3Window && IsMeteorPostInWindow(giantMeteorDescentPost, timeSec);
        if (!inStage3Window && !useGiantMeteorPost)
        {
            if (IsMeteorPostInWindow(meteorDescentPost, timeSec)) EvaluateMeteorDescentPost(timeSec, meteorDescentPost, false);
            else ClearOnlyMeteorDescentPost();
        }
        EvaluateCameraRecoil(timeSec);
        // 屏幕空间巨型陨石在相机震退之后刷新，确保震退/FOV变化时依旧 0 延迟死锁云洞正中
        EvaluateGiantMeteor(timeSec);
        if (inStage3Window)
        {
            EnsureStage3Post();
            var post = stage3DescentPost;
            float start = stage3PostCustomTiming ? post.startTime : giantMeteor.stage3StartTime;
            float end = stage3PostCustomTiming ? post.endTime : Mathf.Max(start + 0.05f, giantMeteor.stage3EndTime);
            if (post.enabled && (Application.isPlaying || post.previewInEditMode) && timeSec >= start && timeSec <= end && giantMeteor.stage3PostIntensity > 0.001f)
                EvaluateMeteorDescentPost(timeSec, post, true, start, end, Mathf.Clamp(giantMeteor.stage3PostIntensity, 0f, 1.5f));
            else ClearOnlyMeteorDescentPost();
        }
        else if (useGiantMeteorPost) EvaluateMeteorDescentPost(timeSec, giantMeteorDescentPost, true); // 先更新巨型陨石位置，再取后处理中心。
        UpdateStage3Bloom(inStage3Window);
        Vector3 stage3Position = default, stage3Forward = default;
        Camera stage3Cam = inStage3Window ? UpdateStage3Ground(timeSec, out stage3Position, out stage3Forward) : null;
        if (inStage3Window && giantMeteor.stage3WindEnabled)
        {
            Camera cam = stage3Cam;
            if (cam != null)
            {
                float s3Start = giantMeteor.stage3StartTime, s3End = Mathf.Max(giantMeteor.stage3EndTime, s3Start + 0.05f);
                float localTime = Mathf.Max(0f, timeSec - s3Start), progress = Mathf.Clamp01(localTime / (s3End - s3Start));
                bool continuousFlow = giantMeteor.stage3WindContinuousFlow;
                stage3RadialWind.Update(this, cam, stage3Position, stage3Forward, continuousFlow ? stage3WindFlowTime : localTime, continuousFlow ? Mathf.Max(progress, 0.08f) : progress, new Stage3RadialWind.Config
                {
                    texture = giantMeteor.stage3WindTexture,
                    noiseTexture = giantMeteor.stage3WindNoiseTexture,
                    originOffset = giantMeteor.stage3WindOriginOffset,
                    bottomRadius = giantMeteor.stage3WindBottomRadius,
                    innerJitter = giantMeteor.stage3WindInnerJitter,
                    centerDepth = giantMeteor.stage3WindCenterDepth,
                    topRadius = giantMeteor.stage3WindTopRadius,
                    height = giantMeteor.stage3WindHeight,
                    arcAngleDeg = giantMeteor.stage3WindArcAngleDeg,
                    depthScale = giantMeteor.stage3WindDepthScale,
                    flattenAmount = giantMeteor.stage3WindFlattenAmount,
                    speed = continuousFlow ? 1f : giantMeteor.stage3WindSpeed,
                    wideTileU = giantMeteor.stage3WindWideTileU,
                    wideStrength = giantMeteor.stage3WindWideStrength,
                    cloudStrength = giantMeteor.stage3WindCloudStrength,
                    detailStrength = giantMeteor.stage3WindDetailStrength,
                    fineStrength = giantMeteor.stage3WindFineStrength,
                    mistStrength = giantMeteor.stage3WindMistStrength,
                    cutThreshold = giantMeteor.stage3WindCutThreshold,
                    nearColor = giantMeteor.stage3WindNearColor,
                    farColor = giantMeteor.stage3WindFarColor,
                    opacity = giantMeteor.stage3WindOpacity,
                });
            }
            else stage3RadialWind.Hide();
        }
        else stage3RadialWind.Hide();

        if (inStage3Window && giantMeteor.stage3GroundWaveEnabled)
        {
            giantMeteor.EnsureStage3GroundWaveLighting();
            Camera cam = stage3Cam;
            float localTime = Mathf.Max(0f, timeSec - giantMeteor.stage3StartTime);
            float progress = Mathf.Clamp01(localTime / Mathf.Max(0.05f, giantMeteor.stage3EndTime - giantMeteor.stage3StartTime));
            bool continuousWave = giantMeteor.stage3GroundWaveContinuousFlow;
            stage3GroundWave.Update(this, cam, stage3Position, stage3Forward, ResolveGiantMeteor(), continuousWave ? stage3GroundWaveFlowTime : localTime, continuousWave ? Mathf.Max(progress, 0.12f) : progress, new Stage3GroundWave.Config
            {
                styleTexture = giantMeteor.stage3GroundWaveStyleTexture,
                controlTexture = giantMeteor.stage3GroundWaveControlTexture,
                originOffset = giantMeteor.stage3GroundWaveOriginOffset,
                centerGap = giantMeteor.stage3GroundWaveCenterGap,
                wingWidth = giantMeteor.stage3GroundWaveWingWidth,
                innerHeight = giantMeteor.stage3GroundWaveInnerHeight,
                outerHeight = giantMeteor.stage3GroundWaveOuterHeight,
                baseLift = giantMeteor.stage3GroundWaveBaseLift,
                upCurvePower = giantMeteor.stage3GroundWaveUpCurvePower,
                sweepForward = giantMeteor.stage3GroundWaveSweepForward,
                curlBack = giantMeteor.stage3GroundWaveCurlBack,
                backLayerDepth = giantMeteor.stage3GroundWaveBackLayerDepth,
                crestSwell = giantMeteor.stage3GroundWaveCrestSwell,
                speed = continuousWave ? 1f : giantMeteor.stage3GroundWaveSpeed,
                styleTileU = giantMeteor.stage3GroundWaveStyleTileU,
                noiseTileU = giantMeteor.stage3GroundWaveNoiseTileU,
                styleBalance = giantMeteor.stage3GroundWaveStyleBalance,
                distortStrength = giantMeteor.stage3GroundWaveDistortStrength,
                erosionStrength = giantMeteor.stage3GroundWaveErosionStrength,
                regionMaskStrength = giantMeteor.stage3GroundWaveRegionMaskStrength,
                detailStrength = giantMeteor.stage3GroundWaveDetailStrength,
                cutThreshold = giantMeteor.stage3GroundWaveCutThreshold,
                edgeSoftness = giantMeteor.stage3GroundWaveEdgeSoftness,
                dustFringeStrength = giantMeteor.stage3GroundWaveDustFringeStrength,
                bottomEdgeNoise = giantMeteor.stage3GroundWaveBottomEdgeNoise,
                coreColor = giantMeteor.stage3GroundWaveCoreColor,
                midColor = giantMeteor.stage3GroundWaveMidColor,
                shadowColor = giantMeteor.stage3GroundWaveShadowColor,
                groundEdgeColor = giantMeteor.stage3GroundWaveGroundEdgeColor,
                backDustColor = giantMeteor.stage3GroundWaveBackDustColor,
                backDustOpacity = giantMeteor.stage3GroundWaveBackDustOpacity,
                opacity = giantMeteor.stage3GroundWaveOpacity,
                sunLightColor = giantMeteor.stage3GroundWaveSunLightColor,
                sunLightIntensity = giantMeteor.stage3GroundWaveSunLightIntensity,
                sunRimStrength = giantMeteor.stage3GroundWaveSunRimStrength,
                sunWrap = giantMeteor.stage3GroundWaveSunWrap,
                softDepthFade = giantMeteor.stage3GroundWaveSoftDepthFade,
                contactGlow = giantMeteor.stage3GroundWaveContactGlow,
                bottomLightScale = giantMeteor.stage3GroundWaveBottomLightScale,
                topLightScale = giantMeteor.stage3GroundWaveTopLightScale,
                lightStartV = giantMeteor.stage3GroundWaveLightStartV,
                lightPower = giantMeteor.stage3GroundWaveLightPower,
                linkMeteorHeight = giantMeteor.stage3GroundWaveLinkMeteorHeight,
                meteorHighLight = giantMeteor.stage3GroundWaveMeteorHighLight,
                meteorLowLight = giantMeteor.stage3GroundWaveMeteorLowLight,
                meteorHighY = giantMeteor.stage3GroundWaveMeteorHighY,
                meteorLowY = giantMeteor.stage3GroundWaveMeteorLowY,
                meteorLightPower = giantMeteor.stage3GroundWaveMeteorLightPower,
                maxBrightness = giantMeteor.stage3GroundWaveMaxBrightness,
            });
        }
        else stage3GroundWave.Hide();

        if (inStage3Window && giantMeteor.stage3BgRainEnabled)
        {
            Camera cam = ResolveRecoilCamera() ?? Camera.main;
            giantMeteor.EnsureStage3RainLayers();
            var track = Stage2Rain;
            var rain = track.settings;
            Transform template = track.templateOverride ? track.templateOverride : ResolveYHSmokeRoot();
            ParticleSystem trailSource = null;
            if (template && giantMeteor.stage3BgRainTrailEnabled && giantMeteor.stage3BgRainTrailRatio > 0.001f && giantMeteor.stage3BgRainTrailOpacity > 0.001f)
            {
                Transform smoke = track.rainSmokeSource;
                if (!smoke || smoke == template || !smoke.TryGetComponent(out trailSource))
                {
                    smoke = template.Find("Prefab_Smoke_Normal_Based_Lit_2");
                    if (smoke) smoke.TryGetComponent(out trailSource);
                }
            }
            float localTime = Mathf.Max(0f, timeSec - giantMeteor.stage3StartTime);
            float progress = Mathf.Clamp01(localTime / Mathf.Max(0.05f, giantMeteor.stage3EndTime - giantMeteor.stage3StartTime));
            bool continuousRain = giantMeteor.stage3BgRainContinuousFlow;
            stage3BgRain.Update(this, cam, ResolveGiantMeteor(), template, trailSource, continuousRain ? stage3BgRainFlowTime : localTime,
                continuousRain ? Mathf.Max(progress, 0.12f) : progress, new Stage3BackgroundRain.Config
            {
                midLayer = giantMeteor.stage3BgRainMid,
                farLayer = giantMeteor.stage3BgRainFar,
                midBaseScale = rain.mid.scale,
                farBaseScale = rain.far.scale,
                seed = giantMeteor.stage3BgRainSeed,
                continuous = continuousRain,
                trailTint = giantMeteor.stage3BgRainTrailTint,
                trailSpeed = giantMeteor.stage3BgRainTrailSpeed,
                trailEnabled = giantMeteor.stage3BgRainTrailEnabled,
                trailRatio = giantMeteor.stage3BgRainTrailRatio,
                trailWidthScale = giantMeteor.stage3BgRainTrailWidthScale,
                trailLength = giantMeteor.stage3BgRainTrailLength,
                trailBrightness = giantMeteor.stage3BgRainTrailBrightness,
                trailOpacity = giantMeteor.stage3BgRainTrailOpacity,
                trailFireScale = giantMeteor.stage3BgRainTrailFireScale,
            });
        }
        else stage3BgRain.Hide();
    }

    private UnityEngine.Rendering.Volume stage3BloomVolume;
    private readonly Stage3RadialWind stage3RadialWind = new Stage3RadialWind();
    private float stage3WindFlowTime;
    private readonly Stage3GroundWave stage3GroundWave = new Stage3GroundWave();
    private float stage3GroundWaveFlowTime;
    public float Stage3WaveMeteorBottomY => stage3GroundWave.LastMeteorBottomY;
    public float Stage3WaveMeteorLightMul => stage3GroundWave.LastMeteorLightMul;
    private readonly Stage3BackgroundRain stage3BgRain = new Stage3BackgroundRain();
    private float stage3BgRainFlowTime;
    private static readonly int GroundAtmoId = Shader.PropertyToID("_Stage3GroundAtmo"), GroundTintId = Shader.PropertyToID("_Stage3GroundWarmTint"), HorizonFogId = Shader.PropertyToID("_Stage3HorizonFogColor");
    private static BurstSequenceController atmosphereOwner;

    private void UpdateStage3Atmosphere(bool active)
    {
        if (!active && atmosphereOwner != this) return;
        atmosphereOwner = active ? this : null;
        Vector2 range = active ? giantMeteor.stage3HorizonFogRange : Vector2.zero;
        Shader.SetGlobalVector(GroundAtmoId, active ? new Vector4(giantMeteor.stage3GroundWarmStrength, giantMeteor.stage3GroundSunRim, range.x, Mathf.Max(0.1f, range.y - range.x)) : Vector4.zero);
        Shader.SetGlobalVector(GroundTintId, active ? new Vector4(1.05f, 0.68f, 0.38f, 1f) : Vector4.zero);
        Shader.SetGlobalVector(HorizonFogId, active ? (Vector4)giantMeteor.stage3HorizonFogColor : Vector4.zero);
    }

    private bool stage3SwarmSuppressed;
    private Transform stage3Plane;
    private float Stage3Progress(float time) => Mathf.Clamp01((time - giantMeteor.stage3StartTime) / Mathf.Max(0.05f, giantMeteor.stage3EndTime - giantMeteor.stage3StartTime));

    private Camera UpdateStage3Ground(float time, out Vector3 position, out Vector3 forward)
    {
        Camera cam = stage3StableCamera ? stage3StableCamera : ResolveRecoilCamera() ?? Camera.main;
        position = stage3StableCamera ? stage3StablePosition : cam ? cam.transform.position : Vector3.zero;
        forward = stage3StableCamera ? stage3StableForward : cam ? Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up).normalized : Vector3.forward;
        if (forward.sqrMagnitude < 1e-6f) forward = Vector3.forward;
        var gm = giantMeteor;
        fracturedGround.SetDetail(gm.stage3DetailedGround);
        if (!cam || !gm.stage3ReuseGround)
        {
            fracturedGround.Hide();
            return cam;
        }
        GetStage2ImpactRange(out float impactStart, out float impactEnd);
        var rain = Stage2Rain;
        Transform ground = rain.impactGround ? rain.impactGround : meteorSwarm?.rainGround;
        if (!ground)
        {
            if (!stage3Plane) stage3Plane = ResolveStage2ImpactGround();
            ground = stage3Plane;
        }
        if (!ground || !rain.impact.enabled || !rain.impact.burstEnabled || rain.ImpactCount == 0 || rain.impact.burstStyle.groundCrackWidth <= 0f)
        {
            fracturedGround.Hide();
            return cam;
        }
        if (!fracturedGround.CanHold(ground) || preparedRainSeed != rain.settings.seed || preparedImpactStart != impactStart || preparedImpactEnd != impactEnd)
        {
            fracturedGround.Hide();
            if (!TryGetRainBasis(out var basis, out var startBasis)) return cam;
            GetStage2RainRange(out float start, out float end);
            PrepareStage2Rain(basis, startBasis, 0, start, end, impactStart, impactEnd, ground);
            preparedRainSeed = rain.settings.seed;
            preparedImpactStart = impactStart;
            preparedImpactEnd = impactEnd;
        }
        var style = rain.impact.burstStyle;
        bool keepRidges = gm.stage3KeepRidges && style.ridgeScale > 0.001f && style.craterRadius > 0.001f && EnsureRidgeResources();
        gm.EnsureFloatSettings();
        float earliest = gm.stage3StartTime + 0.05f;
        float riseEnd = Mathf.Clamp(gm.stage3FloatRiseEndTime, earliest, Mathf.Max(earliest, gm.stage3EndTime));
        fracturedGround.HoldStage3(impactEnd, time, riseEnd, position, gm);
        fracturedGround.HoldRidges(impactEnd, rain.impact, gm.stage3PeakRidges, gm.stage3RidgeLift, ridgeMesh, keepRidges ? ridgeMaterial : null, rain.impactBurstNoise);
        return cam;
    }


    private bool IsInStage3Window(float timeSec) => giantMeteor != null && giantMeteor.enabled && giantMeteor.stage3Enabled
            && (Application.isPlaying || (previewInEditMode && giantMeteor.previewInEditMode))
            && timeSec >= giantMeteor.stage3StartTime - 0.0001f && timeSec <= Mathf.Max(giantMeteor.stage3EndTime, giantMeteor.stage3StartTime + 0.05f) + 0.0001f;

    private bool IsStage3BgRainContinuousActive() =>
        giantMeteor != null && giantMeteor.stage3BgRainEnabled && giantMeteor.stage3BgRainContinuousFlow && stage3BgRain.IsVisible;

    private void AdvanceStage3BgRainFlow(float dt)
    {
        if (!IsStage3BgRainContinuousActive() || dt <= 0f) return;
        stage3BgRainFlowTime += Mathf.Min(dt, 0.05f);
    }


    private bool IsStage3GroundWaveContinuousActive() =>
        giantMeteor != null && giantMeteor.stage3GroundWaveEnabled && giantMeteor.stage3GroundWaveContinuousFlow && stage3GroundWave.IsVisible;

    private void AdvanceStage3GroundWaveFlow(float dt)
    {
        if (!IsStage3GroundWaveContinuousActive() || dt <= 0f) return;
        stage3GroundWaveFlowTime = (stage3GroundWaveFlowTime + Mathf.Min(dt, 0.05f) * Mathf.Max(0f, giantMeteor.stage3GroundWaveSpeed)) % 10000f;
    }

    private void UpdatePausedStage3Flow(float dt)
    {
        if (IsStage3WindContinuousActive())
        {
            AdvanceStage3WindFlow(dt);
            stage3RadialWind.SetWindTime(stage3WindFlowTime);
        }
        if (IsStage3GroundWaveContinuousActive())
        {
            AdvanceStage3GroundWaveFlow(dt);
            stage3GroundWave.SetWaveTime(stage3GroundWaveFlowTime);
        }
        if (IsStage3BgRainContinuousActive())
        {
            AdvanceStage3BgRainFlow(dt);
            stage3BgRain.SetFlowTime(stage3BgRainFlowTime);
        }
    }

    private bool IsStage3WindContinuousActive() =>
        giantMeteor != null && giantMeteor.stage3WindEnabled && giantMeteor.stage3WindContinuousFlow && stage3RadialWind.IsVisible;

    private void AdvanceStage3WindFlow(float dt)
    {
        if (!IsStage3WindContinuousActive() || dt <= 0f) return;
        stage3WindFlowTime = (stage3WindFlowTime + Mathf.Min(dt, 0.05f) * Mathf.Max(0f, giantMeteor.stage3WindSpeed)) % 10000f;
    }
    private UnityEngine.Rendering.VolumeProfile stage3BloomProfile;
    private UnityEngine.Rendering.Universal.Bloom stage3Bloom;

    private void UpdateStage3Bloom(bool active)
    {
        if (!active || giantMeteor == null || giantMeteor.stage3BloomIntensity <= 0.001f)
        {
            if (stage3BloomVolume != null)
            {
                stage3BloomVolume.weight = 0f;
                stage3BloomVolume.enabled = false;
            }
            return;
        }
        if (stage3BloomVolume == null)
        {
            var go = new GameObject("Stage3_MeteorBloomVolume") { hideFlags = HideFlags.HideAndDontSave, layer = 0 };
            if (go.scene != gameObject.scene && gameObject.scene.isLoaded) SceneManager.MoveGameObjectToScene(go, gameObject.scene);
            stage3BloomProfile = ScriptableObject.CreateInstance<UnityEngine.Rendering.VolumeProfile>();
            stage3BloomProfile.hideFlags = HideFlags.HideAndDontSave;
            stage3Bloom = stage3BloomProfile.Add<UnityEngine.Rendering.Universal.Bloom>(true);
            stage3BloomVolume = go.AddComponent<UnityEngine.Rendering.Volume>();
            stage3BloomVolume.isGlobal = true;
            stage3BloomVolume.priority = 999f;
            stage3BloomVolume.sharedProfile = stage3BloomProfile;
        }
        stage3Bloom.threshold.Override(1.2f);
        stage3Bloom.intensity.Override(giantMeteor.stage3BloomIntensity);
        stage3Bloom.scatter.Override(giantMeteor.stage3BloomScatter);
        stage3Bloom.clamp.Override(24f);
        stage3Bloom.tint.Override(giantMeteor.stage3BloomTint);
        stage3Bloom.highQualityFiltering.Override(true);
        stage3Bloom.maxIterations.Override(8);
        stage3BloomVolume.weight = 1f;
        stage3BloomVolume.enabled = true;
    }

    private void CleanupStage3Bloom()
    {
        if (stage3BloomVolume != null)
        {
            GameObject go = stage3BloomVolume.gameObject;
            stage3BloomVolume = null;
            if (Application.isPlaying) Destroy(go);
            else DestroyImmediate(go);
        }
        if (stage3Bloom != null)
        {
            var bloom = stage3Bloom;
            stage3Bloom = null;
            if (Application.isPlaying) Destroy(bloom);
            else DestroyImmediate(bloom);
        }
        if (stage3BloomProfile != null)
        {
            var prof = stage3BloomProfile;
            stage3BloomProfile = null;
            if (Application.isPlaying) Destroy(prof);
            else DestroyImmediate(prof);
        }
    }

    private void ClearImpactPostIfActive()
    {
        stage3RadialWind.Hide();
        stage3GroundWave.Hide();
        stage3BgRain.Hide();
        UpdateStage3Atmosphere(false);
        stage3SwarmSuppressed = false;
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
            if (shouldReEvalSwarm && !IsInStage3Window(currentTime))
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
            if (IsInStage3Window(currentTime)) UpdateStage3Ground(currentTime, out _, out _);
        }
    }

    private void EditorTick()
    {
        if (Application.isPlaying || !gameObject.scene.isLoaded) return;
        ApplyPendingValidation();
        if (!previewInEditMode) return;
        if (!isPlayingInEditor)
        {
            if (float.IsNaN(lastEvaluatedTime)) Evaluate(currentTime);
            if (IsStage3WindContinuousActive() || IsStage3GroundWaveContinuousActive() || IsStage3BgRainContinuousActive())
            {
                double idleNow = EditorApplication.timeSinceStartup;
                double idleDt = idleNow - lastEditorTime;
                if (idleDt < 0.0) lastEditorTime = idleNow;
                else if (idleDt >= 0.016)
                {
                    lastEditorTime = idleNow;
                    UpdatePausedStage3Flow((float)idleDt);
                    SceneView.RepaintAll();
                    EditorApplication.QueuePlayerLoopUpdate();
                }
            }
            return;
        }

        double now = EditorApplication.timeSinceStartup;
        float dt = Mathf.Clamp((float)(now - lastEditorTime), 0f, 0.05f);
        lastEditorTime = now;

        AdvanceStage3WindFlow(dt);
        AdvanceStage3GroundWaveFlow(dt);
        AdvanceStage3BgRainFlow(dt);
        AdvanceTime(dt * playbackSpeed);
        Evaluate(currentTime);
        SceneView.RepaintAll();
        EditorApplication.QueuePlayerLoopUpdate();
    }
#endif
}
