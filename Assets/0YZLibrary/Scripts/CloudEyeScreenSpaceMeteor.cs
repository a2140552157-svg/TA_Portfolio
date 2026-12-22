using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

/// <summary>
/// 将巨型陨石固定锚定在真实世界天空的风暴云洞方向上，并按参考 FOV 下的屏幕高度占比换算真实天体立体角尺寸。
/// - 位置严格锁定在世界天空云洞射线（完全不随相机转头移动，低头看地时陨石稳稳留在头顶天空中，绝不粘屏幕）；
/// - 尺度按网格原始 local bounds 与参考 FOV 反算，自动钳制在相机远近裁面安全天穹球壳内防止穿切。
/// </summary>
[ExecuteAlways]
[DisallowMultipleComponent]
public sealed class CloudEyeScreenSpaceMeteor : MonoBehaviour
{
    private const string TargetSceneName = "Overview Scene Normal";
    private const string TargetMeteorName = "陨石";
    private static readonly int Stage2HeightId = Shader.PropertyToID("_Stage2MeteorHeight");
    private static readonly int Stage2ScreenId = Shader.PropertyToID("_Stage2MeteorScreen");
    private static readonly int Stage3GlowId = Shader.PropertyToID("_Stage3BottomGlow");
    private MaterialPropertyBlock heightBlock;
    private bool heightApplied;

    public struct TimelineControlState
    {
        public bool active;
        public bool visible;
        public float screenRatioMultiplier;
        public Vector2 viewportOffsetDelta;

        // Stage-2 切场后巨型压境天体覆盖（true 时走精确球面正弦投影，支持超大张角压顶且永不穿近远裁面）
        public bool useStage2Override;
        public Vector3 stage2SkyDirection;
        public float stage2AngularRadiusDeg;
        public bool stage2OverrideCloudComposite;
        public float stage2CloudOcclusion;
        public float stage2GlowWrap;
        public float stage2AerialHaze;
        public bool stage2FrontOnlyOcclusion;
        public Vector2 stage2FrontPlaneDirXZ;
        public float stage2FrontCutoffRatio;
        public float stage2FrontFeatherRatio;
        public bool overrideMeteorVfx;
        public bool meteorVfxEnabled;
        public float vaporForwardTiltDeg;
        public float stage3BottomGlowStrength;
    }

    [Header("天空云洞锚定（固定在天上，绝不跟镜头转）")]
    [InspectorName("基准相机（留空自动用主相机）")]
    public Camera targetCamera;

    [InspectorName("自动锚定风暴云洞世界中心")]
    [Tooltip("开启后严格锁定在超级风暴云洞的真实世界方向上；关闭则固定在世界正上方天顶，绝不跟随相机转头")]
    public bool alignToCloudEye = true;

    [InspectorName("云洞内水平偏移 (世界 X / Z)")]
    [Tooltip("在天空云洞水平面上微调陨石位置（按风暴半径比例，固定在天上不随镜头转动）")]
    public Vector2 viewportOffset = Vector2.zero;

    [Header("天体占比与安全天穹距离")]
    [InspectorName("正视云洞时的屏幕高度占比"), Range(0.05f, 1.35f)]
    [Tooltip("仰头直视云洞时陨石占屏幕垂直高度的比例：约 0.44~0.52 对应塞满云洞中央的宏大天体比例")]
    public float screenHeightRatio = 0.46f;

    [InspectorName("参考基准 FOV（0=跟随相机）"), Range(0f, 120f)]
    [Tooltip("用于换算固定天体张角的参考 FOV（默认 72° 匹配主相机，爆炸广角震退时与云洞保持一致真实透视）")]
    public float referenceFov = 72f;

    [InspectorName("天穹球壳放置距离（米）"), Range(15f, 800f)]
    [Tooltip("沿真实天空云洞方向放置的距离；自动按相机 Far/Near 裁面保护，绝不切穿前后表面")]
    public float placementDistance = 300f;

    [Header("破云联动")]
    [InspectorName("仅破云开洞时显现")]
    [Tooltip("关闭：常驻云洞中央方便实时构图调参；开启：云洞闭合时自动隐藏，爆发破云时按比例曲线从洞心显现")]
    public bool syncWithCloudEyeBreach = false;

    [InspectorName("破云显形阈值"), Range(0.01f, 0.6f)]
    public float breachAppearThreshold = 0.08f;

    [InspectorName("破云进场屏幕比例曲线")]
    public AnimationCurve breachScaleCurve = new AnimationCurve(
        new Keyframe(0.00f, 0.22f, 0f, 2.2f),
        new Keyframe(0.35f, 0.78f, 1.1f, 1.1f),
        new Keyframe(1.00f, 1.00f, 0f, 0f)
    );

    [Header("云洞真实穿云融合（嵌在云洞后方，把洞口填满）")]
    [InspectorName("嵌入云洞后方（前景云层真实遮挡）")]
    [Tooltip("开启后体积云与洞口金光会真实渲染在巨型陨石前方，彻底消除贴在屏幕上的硬边感")]
    public bool embedBehindClouds = true;

    [InspectorName("自动按云洞开口撑满尺寸")]
    [Tooltip("开启后自动匹配当前风暴破洞的真实视觉开口尺寸并略微放大，使陨石完全填满洞口、边缘藏入四周旋卷云壁后方")]
    public bool autoFillCloudHole = true;

    [InspectorName("填满洞口留边倍率"), Range(0.6f, 2.2f)]
    [Tooltip("相对云洞裸露开口直径的倍率：约 1.28~1.45 刚好完全填满洞口并让四周翻卷云浪包裹边缘")]
    public float holeFillOverscan = 1.36f;

    [InspectorName("前景云层遮挡强度"), Range(0f, 1f)]
    public float cloudOcclusionStrength = 1f;

    [InspectorName("洞口金光包裹强度"), Range(0f, 1.5f)]
    public float glowWrapStrength = 0.78f;

    [InspectorName("高空暖雾空气透视"), Range(0f, 0.85f)]
    public float aerialHazeStrength = 0.24f;

    [InspectorName("启用第二境陨石火焰与汽波特效")]
    public bool enableStage2MeteorVfx = true;

    private Camera cachedFallbackCam;
    private Renderer[] cachedRenderers;
    private Bounds cachedLocalBounds;
    private bool hasLocalBounds;
    private bool hasParticleSystem;
    private float cachedMeshDiameter = 1f;
    private Vector3 lastValidSkyDirection = Vector3.up;
    private UnityEngine.Object timelineOwner;
    private TimelineControlState timelineControl;
    [System.NonSerialized] internal MeteorReentryVaporShell vaporShell;
    public bool IsStage2Active => timelineControl.active && timelineControl.visible && timelineControl.useStage2Override;
    internal bool EffectiveMeteorVfxEnabled => !(timelineControl.active && !timelineControl.visible)
        && (timelineControl.active && timelineControl.overrideMeteorVfx ? timelineControl.meteorVfxEnabled : enableStage2MeteorVfx);
    internal Quaternion VaporRotationOffset
    {
        get
        {
            if (!timelineControl.active || Mathf.Abs(timelineControl.vaporForwardTiltDeg) <= 1e-4f) return Quaternion.identity;
            Vector3 fwd = new Vector3(timelineControl.stage2FrontPlaneDirXZ.x, 0f, timelineControl.stage2FrontPlaneDirXZ.y);
            if (fwd.sqrMagnitude <= 1e-4f) fwd = Vector3.forward;
            return Quaternion.AngleAxis(-timelineControl.vaporForwardTiltDeg, Vector3.Cross(Vector3.up, fwd).normalized);
        }
    }
    public Vector3 CurrentWorldCenter => transform.TransformPoint(cachedLocalBounds.center);
    public float LastBottomViewportY { get; private set; } = 0.7f;
    public float CurrentWorldRadius
    {
        get
        {
            Vector3 s = transform.lossyScale;
            return cachedMeshDiameter * 0.5f * Mathf.Max(Mathf.Abs(s.x),Mathf.Max(Mathf.Abs(s.y),Mathf.Abs(s.z)));
        }
    }
    internal float? Stage2Age
    {
        get
        {
            if (!(timelineOwner is BurstSequenceController seq) || !seq || seq.giantMeteor == null) return null;
            var cut = seq.cameraCutPullback;
            float start = seq.giantMeteor.stage2SyncWithCameraCut && cut != null && cut.enabled ? cut.startTime : seq.giantMeteor.stage2SwitchTime;
            return Mathf.Max(0,seq.currentTime - start);
        }
    }
    private void EnsureVaporShell()
    {
        if (!this || !isActiveAndEnabled || hasParticleSystem || gameObject.scene.name != TargetSceneName || transform.parent || name != TargetMeteorName || GetComponent<MeteorReentryVaporShell>()) return;
#if UNITY_EDITOR
        if (!Application.isPlaying)
        {
            if (!UnityEditor.EditorApplication.isPlayingOrWillChangePlaymode)
                UnityEditor.Undo.AddComponent<MeteorReentryVaporShell>(gameObject);
            return;
        }
#endif
        gameObject.AddComponent<MeteorReentryVaporShell>();
    }

    private int placedFrame = -1;
    private Camera placedCamera;
    private Matrix4x4 placedView, placedProjection, placedTransform;

    public void SetTimelineControl(UnityEngine.Object owner, TimelineControlState state)
    {
        if (owner == null) return;
        timelineOwner = owner;
        timelineControl = state;
        ApplyScreenSpacePlacement(forceRefreshBounds: false);
        placedFrame = -1;
        if (Application.isPlaying && state.active && state.visible && state.useStage2Override && state.stage2AngularRadiusDeg > 1f)
        {
            placedCamera = ResolveGameCamera();
            if (!placedCamera) return;
            placedFrame = Time.frameCount;
            placedView = placedCamera.worldToCameraMatrix;
            placedProjection = placedCamera.projectionMatrix;
            placedTransform = transform.localToWorldMatrix;
        }
    }

    public bool TryGetTimelineWorldCenter(out Vector3 worldCenter)
    {
        worldCenter = Vector3.zero;
        if (!isActiveAndEnabled || !timelineControl.active || !timelineControl.visible) return false;
        worldCenter = transform.TransformPoint(cachedLocalBounds.center);
        return true;
    }

    public void ClearTimelineControl(UnityEngine.Object owner)
    {
        if (owner != null && timelineOwner != null && !ReferenceEquals(timelineOwner, owner))
        {
            return;
        }
        bool wasActive = timelineControl.active;
        timelineOwner = null;
        timelineControl = default;
        if (wasActive && isActiveAndEnabled)
        {
            ApplyScreenSpacePlacement(forceRefreshBounds: false);
        }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void EnsureRuntimeMeteorAttached()
    {
        Scene scene = SceneManager.GetActiveScene();
        if (!scene.IsValid() || scene.name != TargetSceneName) return;

#if UNITY_EDITOR
        if (UnityEditor.EditorPrefs.GetBool("TA_Portfolio.CloudEyeScreenSpaceMeteor.AutoAttached.v1", false))
        {
            return;
        }
#endif

        foreach (GameObject root in scene.GetRootGameObjects())
        {
            if (root == null || root.name != TargetMeteorName) continue;
            if (root.GetComponent<ParticleSystem>() != null) continue;

            CloudEyeScreenSpaceMeteor ctrl = root.GetComponent<CloudEyeScreenSpaceMeteor>();
            if (ctrl == null)
            {
                ctrl = root.AddComponent<CloudEyeScreenSpaceMeteor>();
                if (!root.activeSelf) root.SetActive(true);
            }
            ctrl.ApplyScreenSpacePlacement(forceRefreshBounds: true);
            break;
        }
    }

    private void OnEnable()
    {
        hasParticleSystem = GetComponent<ParticleSystem>() != null;
#if UNITY_EDITOR
        if (!Application.isPlaying) UnityEditor.EditorApplication.delayCall += EnsureVaporShell;
        else
#endif
            EnsureVaporShell();
        RefreshCachedBoundsAndRenderers();
        RenderPipelineManager.beginCameraRendering -= OnBeginCameraRendering;
        RenderPipelineManager.beginCameraRendering += OnBeginCameraRendering;
        ApplyScreenSpacePlacement(forceRefreshBounds: false);
    }

    private void OnDisable()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.delayCall -= EnsureVaporShell;
#endif
        if (vaporShell) vaporShell.Hide();
        RenderPipelineManager.beginCameraRendering -= OnBeginCameraRendering;
        SetHeightMask(false);
        CloudExerRendererFeatureV3.ClearSkyMeteorComposite(this);
    }

    private void OnBeginCameraRendering(ScriptableRenderContext context, Camera renderingCam)
    {
        if (renderingCam == null || renderingCam != ResolveGameCamera()) return;
        ApplyScreenSpacePlacement(forceRefreshBounds: false);
    }

    private void OnValidate()
    {
        screenHeightRatio = Mathf.Clamp(screenHeightRatio, 0.05f, 1.35f);
        placementDistance = Mathf.Clamp(placementDistance, 15f, 800f);
        breachAppearThreshold = Mathf.Clamp(breachAppearThreshold, 0.01f, 0.6f);
        holeFillOverscan = Mathf.Clamp(holeFillOverscan, 0.6f, 2.2f);
        cloudOcclusionStrength = Mathf.Clamp01(cloudOcclusionStrength);
        glowWrapStrength = Mathf.Clamp(glowWrapStrength, 0f, 1.5f);
        aerialHazeStrength = Mathf.Clamp(aerialHazeStrength, 0f, 0.85f);
        if (isActiveAndEnabled)
        {
            RefreshCachedBoundsAndRenderers();
            ApplyScreenSpacePlacement(forceRefreshBounds: false);
        }
    }

    private void LateUpdate()
    {
        // 时间轴刚完成定位时去掉重复的 LateUpdate，渲染前仍按最终相机刷新遮挡与汽波。
        if (placedFrame == Time.frameCount && timelineControl.active && placedCamera && placedCamera == ResolveGameCamera()
            && placedView.Equals(placedCamera.worldToCameraMatrix) && placedProjection.Equals(placedCamera.projectionMatrix)
            && placedTransform.Equals(transform.localToWorldMatrix)) return;
        ApplyScreenSpacePlacement(forceRefreshBounds: false);
    }

    public void RefreshCachedBoundsAndRenderers()
    {
        SetHeightMask(false);
        cachedRenderers = GetComponentsInChildren<Renderer>(includeInactive: true);
        hasLocalBounds = TryComputeMeshLocalBounds(out cachedLocalBounds);
        if (hasLocalBounds)
        {
            Vector3 size = cachedLocalBounds.size;
            float avgAxis = (size.x + size.y + size.z) / 3f;
            float maxAxis = Mathf.Max(size.x, Mathf.Max(size.y, size.z));
            // 兼顾不规则陨石的球形平均视觉直径与外接轮廓，旋转时屏幕占比恒定不抖动
            cachedMeshDiameter = Mathf.Max(Mathf.Lerp(avgAxis, maxAxis, 0.45f), 0.0001f);
        }
        else
        {
            cachedLocalBounds = new Bounds(Vector3.zero, Vector3.one);
            cachedMeshDiameter = 1f;
        }
    }

    public void ApplyScreenSpacePlacement(bool forceRefreshBounds = false)
    {
        if (hasParticleSystem) return;
        bool shadeBottom = IsStage2Active;
        if (!shadeBottom) SetHeightMask(false);
        if (forceRefreshBounds || !hasLocalBounds || cachedRenderers == null)
        {
            RefreshCachedBoundsAndRenderers();
        }

        Camera cam = ResolveGameCamera();
        if (cam == null)
        {
            if (vaporShell) vaporShell.SyncTransformAndState(this);
            return;
        }

        // 1. 优先响应 Burst Timeline 外部轨道接管；否则按组件自身设置运行
        float ratioScaleMul = 1f;
        Vector2 extraViewportOffset = Vector2.zero;

        if (timelineControl.active)
        {
            bool visible = timelineControl.visible;
            SetRenderersVisible(visible);
            if (!visible)
            {
                CloudExerRendererFeatureV3.ClearSkyMeteorComposite(this);
                if (vaporShell) vaporShell.SyncTransformAndState(this);
                return;
            }

            ratioScaleMul = Mathf.Max(0.01f, timelineControl.screenRatioMultiplier);
            extraViewportOffset = timelineControl.viewportOffsetDelta;
        }
        else if (syncWithCloudEyeBreach)
        {
            float eyeOpen = CloudExerRendererFeatureV3.ActiveSuperstormTelemetry.valid
                ? CloudExerRendererFeatureV3.ActiveSuperstormTelemetry.eyeOpenAmount
                : 0f;
            bool visible = eyeOpen >= breachAppearThreshold;
            SetRenderersVisible(visible);
            if (!visible)
            {
                CloudExerRendererFeatureV3.ClearSkyMeteorComposite(this);
                if (vaporShell) vaporShell.SyncTransformAndState(this);
                return;
            }

            float u = Mathf.Clamp01((eyeOpen - breachAppearThreshold) / Mathf.Max(1f - breachAppearThreshold, 0.01f));
            ratioScaleMul = breachScaleCurve != null ? Mathf.Max(0.02f, breachScaleCurve.Evaluate(u)) : u;
        }
        else
        {
            SetRenderersVisible(true);
        }

        // 2. 严格固定在世界天空云洞方向（完全与相机朝向无关：低头/转头时稳稳留在头顶云洞中，绝不粘屏幕）
        Vector3 camPos = cam.transform.position;
        Vector2 combinedOffset = viewportOffset + extraViewportOffset;
        Vector3 skyDir = lastValidSkyDirection;
        float baseScreenRatio = screenHeightRatio;
        bool useStage2Angular = timelineControl.active && timelineControl.useStage2Override && timelineControl.stage2AngularRadiusDeg > 1f;

        if (useStage2Angular)
        {
            if (timelineControl.stage2SkyDirection.sqrMagnitude > 1e-4f)
            {
                skyDir = timelineControl.stage2SkyDirection.normalized;
                lastValidSkyDirection = skyDir;
            }
        }
        else if (alignToCloudEye && CloudExerRendererFeatureV3.ActiveSuperstormTelemetry.valid)
        {
            CloudExerRendererFeatureV3.SuperstormTelemetry telemetry = CloudExerRendererFeatureV3.ActiveSuperstormTelemetry;
            float offsetScale = Mathf.Max(telemetry.stormRadius * 0.5f, 1000f);
            Vector3 anchoredEyeWS = telemetry.eyeWorldCenter + new Vector3(combinedOffset.x * offsetScale, 0f, combinedOffset.y * offsetScale);
            Vector3 toEye = anchoredEyeWS - camPos;
            if (toEye.sqrMagnitude > 1f)
            {
                skyDir = toEye.normalized;
                lastValidSkyDirection = skyDir;
            }

            if (autoFillCloudHole)
            {
                float holeFov = referenceFov > 5f ? referenceFov : cam.fieldOfView;
                float holeTanHalf = Mathf.Max(Mathf.Tan(holeFov * 0.5f * Mathf.Deg2Rad), 0.01f);
                float eyeDist = Mathf.Max(toEye.magnitude, 500f);
                // 按破云开口中上部有效眼径反算屏幕高度占比，乘以留边倍率使陨石完全填满洞口并自然藏入四周翻卷云壁后方
                float apertureWorldR = telemetry.stormRadius * Mathf.Max(telemetry.effectiveEyeRadiusRatio, 0.18f) * 0.92f;
                float holeScreenHeight = apertureWorldR / (eyeDist * 1.48f * holeTanHalf);
                baseScreenRatio = Mathf.Clamp(holeScreenHeight * holeFillOverscan, 0.20f, 1.35f);
            }
        }
        else
        {
            Vector3 zenithOffsetDir = new Vector3(combinedOffset.x, 1f, combinedOffset.y);
            skyDir = zenithOffsetDir.sqrMagnitude > 0.0001f ? zenithOffsetDir.normalized : Vector3.up;
        }

        float effectiveScreenRatio = Mathf.Clamp(baseScreenRatio * ratioScaleMul, 0.01f, 1.8f);

        // 3. 换算固定天体立体角尺寸（并严格钳制在相机 Far/Near 安全球壳内）
        float safeDist = Mathf.Max(placementDistance, cam.nearClipPlane + 5f);
        float targetWorldDiameter;
        if (useStage2Angular)
        {
            // 精确 3D 球体正弦投影：R = D * sin(theta)，支持超大遮天张角（如 45°~60° 半角）且保证 D - R 远离近裁面绝不穿切
            float halfRad = Mathf.Clamp(timelineControl.stage2AngularRadiusDeg * ratioScaleMul, 5f, 68f) * Mathf.Deg2Rad;
            float sinHalf = Mathf.Clamp(Mathf.Sin(halfRad), 0.05f, 0.925f);
            float maxSafeDist = (cam.farClipPlane * 0.92f) / (1f + sinHalf * 1.08f);
            float minSafeDist = (cam.nearClipPlane + 4f) / Mathf.Max(1f - sinHalf * 1.08f, 0.06f);
            if (maxSafeDist > minSafeDist)
            {
                safeDist = Mathf.Clamp(safeDist, minSafeDist, maxSafeDist);
            }
            else
            {
                safeDist = Mathf.Max(cam.nearClipPlane + 8f, cam.farClipPlane * 0.45f);
            }
            targetWorldDiameter = 2f * safeDist * sinHalf;
        }
        else if (cam.orthographic)
        {
            float frustumHeight = cam.orthographicSize * 2f;
            targetWorldDiameter = frustumHeight * effectiveScreenRatio;
            float maxSafeDist = Mathf.Max(cam.nearClipPlane + 5f, cam.farClipPlane * 0.88f - targetWorldDiameter * 0.6f);
            safeDist = Mathf.Min(safeDist, maxSafeDist);
        }
        else
        {
            float effectiveFov = referenceFov > 5f ? referenceFov : cam.fieldOfView;
            float tanHalfFov = Mathf.Max(Mathf.Tan(effectiveFov * 0.5f * Mathf.Deg2Rad), 0.01f);
            float halfRatioTan = tanHalfFov * effectiveScreenRatio;
            float maxSafeDist = (cam.farClipPlane * 0.90f) / (1f + halfRatioTan * 1.15f);
            float minSafeDist = (cam.nearClipPlane + 2f) / Mathf.Max(1f - halfRatioTan * 1.15f, 0.2f);
            if (maxSafeDist > minSafeDist)
            {
                safeDist = Mathf.Clamp(safeDist, minSafeDist, maxSafeDist);
            }
            else
            {
                safeDist = Mathf.Max(cam.nearClipPlane + 5f, cam.farClipPlane * 0.45f);
            }
            targetWorldDiameter = 2f * safeDist * tanHalfFov * effectiveScreenRatio;
        }

        float uniformScale = targetWorldDiameter / Mathf.Max(cachedMeshDiameter, 0.0001f);
        uniformScale = Mathf.Clamp(uniformScale, 0.0001f, 50000f);

        // 4. 固定放置在天空云洞世界方向上，保留用户当前朝向不自转（阈值保护避免 Edit Mode 反复标脏）
        Vector3 scaleVec = new Vector3(uniformScale, uniformScale, uniformScale);
        if ((transform.localScale - scaleVec).sqrMagnitude > 1e-6f)
        {
            transform.localScale = scaleVec;
        }

        Vector3 targetWorldCenter = camPos + skyDir * safeDist;
        Vector3 centerOffsetWS = transform.rotation * Vector3.Scale(cachedLocalBounds.center, scaleVec);
        Vector3 targetPos = targetWorldCenter - centerOffsetWS;
        if ((transform.position - targetPos).sqrMagnitude > 1e-6f)
        {
            transform.position = targetPos;
        }

        if (shadeBottom)
        {
            // 用陨石球体上下切线估算可见范围，仰拍时画面下沿与世界最低点不同。
            Vector3 center = cam.transform.InverseTransformDirection(targetWorldCenter - camPos);
            float radius = targetWorldDiameter * 0.5f;
            float top, bottom;
            if (cam.orthographic)
            {
                top = 0.5f + (center.y + radius) / (2f * cam.orthographicSize);
                bottom = 0.5f + (center.y - radius) / (2f * cam.orthographicSize);
            }
            else
            {
                float angle = Mathf.Atan2(center.y,center.z);
                float arc = Mathf.Asin(Mathf.Clamp01(radius / Mathf.Max(0.0001f,new Vector2(center.y,center.z).magnitude)));
                float halfFov = cam.fieldOfView * 0.5f * Mathf.Deg2Rad;
                float scale = 0.5f / Mathf.Tan(halfFov);
                top = 0.5f + Mathf.Tan(Mathf.Clamp(angle + arc,-halfFov,halfFov)) * scale;
                bottom = 0.5f + Mathf.Tan(Mathf.Clamp(angle - arc,-halfFov,halfFov)) * scale;
            }
            top = Mathf.Clamp01(top);
            float bottomY = Mathf.Clamp01(bottom);
            LastBottomViewportY = bottomY;
            float invSpan = 1f / Mathf.Max(top - bottomY,0.0001f);
            Vector4 stage3Glow = Vector4.zero;
            if (timelineControl.active && timelineControl.stage3BottomGlowStrength > 0.001f)
            {
                Vector3 bottomDir = VaporRotationOffset * Vector3.down;
                stage3Glow = new Vector4(bottomDir.x, bottomDir.y, bottomDir.z, timelineControl.stage3BottomGlowStrength);
            }
            SetHeightMask(true,new Vector4(top,invSpan,EffectiveMeteorVfxEnabled ? 1f : 0f,0f),stage3Glow);
        }

        // 5. 将巨型陨石实时世界包围球同步给体积云合成 Pass，使前景云层与洞口金光能真实盖在陨石前方
        if (embedBehindClouds)
        {
            bool overrideComposite = useStage2Angular && timelineControl.stage2OverrideCloudComposite;
            float occ = overrideComposite ? timelineControl.stage2CloudOcclusion : cloudOcclusionStrength;
            float glow = overrideComposite ? timelineControl.stage2GlowWrap : glowWrapStrength;
            float haze = overrideComposite ? timelineControl.stage2AerialHaze : aerialHazeStrength;

            // 若三项叠加均为 0（例如切场后需要纯实体陨石），直接关闭云合成覆盖，让体积云把陨石当普通不透明物体零透底返回
            if (occ <= 0.0001f && glow <= 0.0001f && haze <= 0.0001f)
            {
                CloudExerRendererFeatureV3.ClearSkyMeteorComposite(this);
            }
            else
            {
                Vector3 lossy = transform.lossyScale;
                float maxLossy = Mathf.Max(Mathf.Abs(lossy.x), Mathf.Max(Mathf.Abs(lossy.y), Mathf.Abs(lossy.z)));
                float worldRadius = Mathf.Max(cachedLocalBounds.extents.magnitude * maxLossy, 0.5f);
                Vector3 worldCenter = transform.TransformPoint(cachedLocalBounds.center);
                CloudExerRendererFeatureV3.SetSkyMeteorComposite(this, new CloudExerRendererFeatureV3.SkyMeteorCompositeState
                {
                    active = true,
                    worldCenter = worldCenter,
                    worldRadius = worldRadius,
                    cloudOcclusionStrength = occ,
                    glowWrapStrength = glow,
                    aerialHazeStrength = haze,
                    frontOnlyMode = overrideComposite && timelineControl.stage2FrontOnlyOcclusion,
                    frontPlaneDirXZ = timelineControl.stage2FrontPlaneDirXZ,
                    frontCutoffRatio = timelineControl.stage2FrontCutoffRatio,
                    frontFeatherRatio = timelineControl.stage2FrontFeatherRatio > 0.01f ? timelineControl.stage2FrontFeatherRatio : 0.24f
                });
            }
        }
        else
        {
            CloudExerRendererFeatureV3.ClearSkyMeteorComposite(this);
        }
        if (vaporShell) vaporShell.SyncTransformAndState(this);
    }

    private void SetHeightMask(bool active,Vector4 screen = default,Vector4 stage3Glow = default)
    {
        if ((!active && !heightApplied) || cachedRenderers == null) return;
        heightBlock ??= new MaterialPropertyBlock();
        foreach (Renderer r in cachedRenderers)
        {
            if (r == null) continue;
            r.GetPropertyBlock(heightBlock);
            Vector4 previous = heightBlock.GetVector(Stage2HeightId);
            if (!active && previous.z == 0f) continue;
            Bounds bounds = r.bounds;
            float hadOverrides = previous.z > 0f ? previous.w : (heightBlock.isEmpty ? 0f : 1f);
            Vector4 height = new Vector4(bounds.min.y,1f / Mathf.Max(bounds.size.y,0.0001f),1f,hadOverrides);
            if (active && previous == height && heightBlock.GetVector(Stage2ScreenId) == screen && heightBlock.GetVector(Stage3GlowId) == stage3Glow) continue;
            heightBlock.SetVector(Stage3GlowId,active ? stage3Glow : Vector4.zero);
            heightBlock.SetVector(Stage2ScreenId,screen);
            heightBlock.SetVector(Stage2HeightId,active ? height : Vector4.zero);
            r.SetPropertyBlock(active || hadOverrides > 0f ? heightBlock : null);
        }
        heightApplied = active;
    }

    private void SetRenderersVisible(bool visible)
    {
        if (cachedRenderers == null) return;
        for (int i = 0; i < cachedRenderers.Length; i++)
        {
            if (cachedRenderers[i] != null && cachedRenderers[i].enabled != visible)
            {
                cachedRenderers[i].enabled = visible;
            }
        }
    }

    private Camera ResolveGameCamera()
    {
        if (targetCamera != null && targetCamera.cameraType == CameraType.Game)
        {
            return targetCamera;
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

        Camera[] allCams = Camera.allCameras;
        for (int i = 0; i < allCams.Length; i++)
        {
            if (allCams[i] != null && allCams[i].isActiveAndEnabled && allCams[i].cameraType == CameraType.Game)
            {
                cachedFallbackCam = allCams[i];
                return cachedFallbackCam;
            }
        }
        return null;
    }

    private bool TryComputeMeshLocalBounds(out Bounds localBounds)
    {
        localBounds = default;
        bool initialized = false;
        MeshFilter[] filters = GetComponentsInChildren<MeshFilter>(includeInactive: true);
        Matrix4x4 rootWorldToLocal = transform.worldToLocalMatrix;

        for (int i = 0; i < filters.Length; i++)
        {
            MeshFilter mf = filters[i];
            if (mf == null || mf.sharedMesh == null) continue;

            Bounds mb = mf.sharedMesh.bounds;
            if (mf.transform == transform)
            {
                if (!initialized)
                {
                    localBounds = mb;
                    initialized = true;
                }
                else
                {
                    localBounds.Encapsulate(mb);
                }
            }
            else
            {
                Matrix4x4 childToRoot = rootWorldToLocal * mf.transform.localToWorldMatrix;
                Vector3 c = mb.center;
                Vector3 e = mb.extents;
                for (int sx = -1; sx <= 1; sx += 2)
                for (int sy = -1; sy <= 1; sy += 2)
                for (int sz = -1; sz <= 1; sz += 2)
                {
                    Vector3 corner = childToRoot.MultiplyPoint3x4(c + new Vector3(e.x * sx, e.y * sy, e.z * sz));
                    if (!initialized)
                    {
                        localBounds = new Bounds(corner, Vector3.zero);
                        initialized = true;
                    }
                    else
                    {
                        localBounds.Encapsulate(corner);
                    }
                }
            }
        }
        return initialized;
    }
}
