using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// URP 14 (Unity 2022.3 LTS) 星铁冲击帧屏幕后处理 Renderer Feature：
/// - 挂载到 UniversalRendererData（如 URP-HighFidelity-Renderer）后即刻生效；
/// - 未激活（强度 <= 0.001）时不向管线入队 Pass，零 Blit / 零 RT 开销；
/// - 同时兼容 BurstSequenceController 时间轴直驱与 URP Volume 组件，并支持 Scene/Game 双视口自动追踪爆心。
/// </summary>
public sealed class BurstImpactRendererFeature : ScriptableRendererFeature
{
    [Header("Setup")]
    [Tooltip("默认在 Bloom/Tonemapping 之前执行，让锯齿白环与光束保留 HDR 辉光")]
    [SerializeField] private RenderPassEvent injectionPoint = RenderPassEvent.BeforeRenderingPostProcessing;

    [Tooltip("后处理 Shader（留空将自动查找 Hidden/Custom/URP/BurstImpactPostProcess）")]
    [SerializeField] private Shader postProcessShader;

    [Tooltip("默认 Directional Scratch 拉丝噪声贴图（Controller 或 Volume 未单独指定时自动复用）")]
    [SerializeField] private Texture2D defaultScratchTexture;

    [Tooltip("是否在 Scene 编辑视口中同步预览冲击帧效果")]
    [SerializeField] private bool renderInSceneView = true;


    private Material material;
    private Material meteorPostMaterial;
    private int rainComposite = -1;
    private BurstSpaceCollapseRenderPass collapsePass;
    private BurstImpactRenderPass pass;
    private Stage3RainPass rainPass;

    //--------------------第三镜背景雨--------------------
    private sealed class Stage3RainPass : ScriptableRenderPass
    {
        private static readonly ShaderTagId RainTag = new ShaderTagId("Stage3RainAfterPost");
        private static readonly int DeferRainId = Shader.PropertyToID("_BurstDeferStage3Rain");

        private static readonly int ScaleId = Shader.PropertyToID("_RainPostScale");
        private RTHandle rainColor;
        private Material post;
        private float influence;
        private int composite;

        public void Setup(Material mat, int passIndex, float strength, RenderPassEvent evt)
        {
            post = mat;
            composite = passIndex;
            influence = composite >= 0 ? strength : 0f;
            renderPassEvent = influence > 0f ? evt : RenderPassEvent.AfterRenderingPostProcessing;
        }

        public void Dispose()
        {
            rainColor?.Release();
            rainColor = null;
        }

        // URP 在透明物体之前统一调用 OnCameraSetup，只有入队的相机才跳过雨的常规绘制。
        public override void OnCameraSetup(CommandBuffer cmd, ref RenderingData renderingData)
        {
            cmd.SetGlobalFloat(DeferRainId, 1f);
            if (influence <= 0f) return;
            var desc = renderingData.cameraData.cameraTargetDescriptor;
            desc.depthBufferBits = 0;
            desc.graphicsFormat = UnityEngine.Experimental.Rendering.GraphicsFormat.R16G16B16A16_SFloat;
            RenderingUtils.ReAllocateIfNeeded(ref rainColor, desc, FilterMode.Bilinear, TextureWrapMode.Clamp, name: "_Stage3RainColor");
        }

        public override void Execute(ScriptableRenderContext context, ref RenderingData renderingData)
        {
            // 后处理会交换颜色缓冲，执行时取最新目标，沿用场景深度。
            var renderer = renderingData.cameraData.renderer;
            var cmd = CommandBufferPool.Get("Stage3 Rain After Post");
            var color = renderer.cameraColorTargetHandle;
            CoreUtils.SetRenderTarget(cmd, influence > 0f ? rainColor : color, renderer.cameraDepthTargetHandle, influence > 0f ? ClearFlag.Color : ClearFlag.None, Color.clear);
            context.ExecuteCommandBuffer(cmd);
            cmd.Clear();
            var draw = CreateDrawingSettings(RainTag, ref renderingData, SortingCriteria.CommonTransparent);
            var filter = new FilteringSettings(new RenderQueueRange(2994, 2995), renderingData.cameraData.camera.cullingMask);
            context.DrawRenderers(renderingData.cullResults, ref draw, ref filter);
            if (influence > 0f)
            {
                post.SetFloat(ScaleId, influence);
                Blitter.BlitCameraTexture(cmd, rainColor, color, RenderBufferLoadAction.Load, RenderBufferStoreAction.Store, post, composite);
                context.ExecuteCommandBuffer(cmd);
            }
            CommandBufferPool.Release(cmd);
        }

        public override void OnCameraCleanup(CommandBuffer cmd) => cmd.SetGlobalFloat(DeferRainId, 0f);
    }

    private int endExplosionFramesPass = -1;
    private Stage4EndExplosionFramesRenderPass endExplosionFramesRenderPass;

    private static bool TryResolveEndExplosionFramesSettings(out BurstImpactOverrideState.EndExplosionFramesSettings resolved)
    {
        resolved = BurstImpactOverrideState.CurrentEndExplosionFrames;
        return BurstImpactOverrideState.HasActiveEndExplosionFrames;
    }

    private sealed class Stage4EndExplosionFramesRenderPass : ScriptableRenderPass
    {
        private static readonly int FrameId = Shader.PropertyToID("_EE8FrameTex"), MainId = Shader.PropertyToID("_EE8Main");
        private static readonly int StyleId = Shader.PropertyToID("_EE8Style"), JitterId = Shader.PropertyToID("_EE8Jitter");
        private Material material;
        private int passIndex;
        private BurstImpactOverrideState.EndExplosionFramesSettings data;

        public Stage4EndExplosionFramesRenderPass(RenderPassEvent evt) => renderPassEvent = evt;

        public void SetupData(Material mat, int index, in BurstImpactOverrideState.EndExplosionFramesSettings settings)
        {
            material = mat;
            passIndex = index;
            data = settings;
        }

        public override void Execute(ScriptableRenderContext context, ref RenderingData renderingData)
        {
            var tex = data.frameTexture;
            if (!material || passIndex < 0 || !tex || data.opacity <= 0.001f) return;
            var desc = renderingData.cameraData.cameraTargetDescriptor;
            float screenAspect = desc.width / (float)Mathf.Max(1, desc.height), texAspect = tex.width / (float)Mathf.Max(1, tex.height);
            material.SetTexture(FrameId, tex);
            material.SetVector(MainId, new Vector4(data.opacity, screenAspect, texAspect, data.coverAspect ? 1f : 0f));
            material.SetVector(StyleId, new Vector4(data.brightness, data.contrast, data.zoomScale, 0f));
            material.SetVector(JitterId, new Vector4(data.jitterUV.x, data.jitterUV.y, 0f, 0f));
            var cmd = CommandBufferPool.Get("Stage4EndExplosionFrames");
            Blit(cmd, ref renderingData, material, passIndex);
            context.ExecuteCommandBuffer(cmd);
            cmd.Clear();
            CommandBufferPool.Release(cmd);
        }
    }

    private int endExposurePass = -1;
    private Stage4EndExposureRenderPass endExposureRenderPass;

    private static bool TryResolveEndExposureSettings(out BurstImpactOverrideState.EndExposureSettings resolved)
    {
        resolved = default;
        if (!BurstImpactOverrideState.HasActiveEndExposure) return false;
        resolved = BurstImpactOverrideState.CurrentEndExposure;
        return true;
    }

    private sealed class Stage4EndExposureRenderPass : ScriptableRenderPass
    {
        private static readonly int MainId = Shader.PropertyToID("_EEMain");
        private static readonly int ShapeId = Shader.PropertyToID("_EEShape");
        private static readonly int ExposureId = Shader.PropertyToID("_EEExposure");
        private static readonly int RaysId = Shader.PropertyToID("_EERays");
        private static readonly int GlowId = Shader.PropertyToID("_EEGlow");
        private static readonly int CoreColorId = Shader.PropertyToID("_EECoreColor");
        private static readonly int MidColorId = Shader.PropertyToID("_EEMidColor");
        private static readonly int OuterColorId = Shader.PropertyToID("_EEOuterColor");
        private Material material;
        private int passIndex;
        private BurstImpactOverrideState.EndExposureSettings data;

        public Stage4EndExposureRenderPass(RenderPassEvent evt) => renderPassEvent = evt;

        public void SetupData(Material mat, int index, in BurstImpactOverrideState.EndExposureSettings settings)
        {
            material = mat;
            passIndex = index;
            data = settings;
        }

        private static Vector2 ProjectBottom(Camera cam, in BurstImpactOverrideState.EndExposureSettings d)
        {
            Vector2 uv = d.fallbackCenterUV;
            if (!cam || !d.trackMeteorBottom || d.meteorRadius <= 0f) return uv + d.centerOffsetUV;
            Vector3 c = cam.transform.InverseTransformDirection(d.meteorCenterWS - cam.transform.position);
            if (c.z <= 0.001f) return uv + d.centerOffsetUV;
            float radius = d.meteorRadius * d.bottomRadiusRatio;
            uv.x = cam.WorldToViewportPoint(d.meteorCenterWS).x;
            if (cam.orthographic) uv.y = 0.5f + (c.y - radius) / Mathf.Max(0.0001f, 2f * cam.orthographicSize);
            else
            {
                // 与贴地气浪共用球体下切线的投影方式，爆心随每个视口的机位更新。
                float distYZ = Mathf.Max(0.0001f, new Vector2(c.y, c.z).magnitude);
                float angle = Mathf.Atan2(c.y, c.z) - Mathf.Asin(Mathf.Clamp01(radius / distYZ));
                float halfFov = cam.fieldOfView * 0.5f * Mathf.Deg2Rad;
                float limit = Mathf.Min(halfFov * 1.25f, 1.56f);
                uv.y = 0.5f + Mathf.Tan(Mathf.Clamp(angle, -limit, limit)) / Mathf.Max(0.0001f, 2f * Mathf.Tan(halfFov));
            }
            return uv + d.centerOffsetUV;
        }

        private static void Upload(Material material, Camera cam, float aspect, in BurstImpactOverrideState.EndExposureSettings d)
        {
            Vector2 center = ProjectBottom(cam, d);
            material.SetVector(MainId, new Vector4(d.progress, aspect, center.x, center.y));
            material.SetVector(ShapeId, new Vector4(d.curRadius, d.widthScale, d.upwardBias, d.coreRadius));
            material.SetVector(ExposureId, new Vector4(d.exposureBoost, d.radialBlurStrength, d.radialHighlightBias, d.rayStrength));
            material.SetVector(RaysId, new Vector4(d.rayCount, d.raySharpness, d.rayTime, d.whiteoutProgress * d.whiteoutStrength));
            material.SetVector(GlowId, new Vector4(d.coreGlow, d.midGlow, d.outerGlow, d.maxHdrClamp));
            bool linear = QualitySettings.activeColorSpace == ColorSpace.Linear;
            material.SetVector(CoreColorId, linear ? d.coreColor.linear : d.coreColor);
            material.SetVector(MidColorId, linear ? d.midColor.linear : d.midColor);
            material.SetVector(OuterColorId, linear ? d.outerColor.linear : d.outerColor);
        }

        public override void Execute(ScriptableRenderContext context, ref RenderingData renderingData)
        {
            if (!material || passIndex < 0) return;
            var desc = renderingData.cameraData.cameraTargetDescriptor;
            Upload(material, renderingData.cameraData.camera, desc.width / (float)Mathf.Max(1, desc.height), data);
            var cmd = CommandBufferPool.Get("Stage4EndExposure");
            Blit(cmd, ref renderingData, material, passIndex);
            context.ExecuteCommandBuffer(cmd);
            cmd.Clear();
            CommandBufferPool.Release(cmd);
        }
    }

    private int impactFrame6Pass = -1;
    private Stage4ImpactFrameRenderPass impactFramePass;

    private bool TryResolveImpactFrame6Settings(out BurstImpactOverrideState.ImpactFrame6Settings resolved)
    {
        resolved = default;
        if (!BurstImpactOverrideState.HasActiveImpactFrame6) return false;
        resolved = BurstImpactOverrideState.CurrentImpactFrame6;
        if (!resolved.scratchTexture) resolved.scratchTexture = defaultScratchTexture;
        return true;
    }

    private sealed class Stage4ImpactFrameRenderPass : ScriptableRenderPass
    {
        private static readonly int MainId = Shader.PropertyToID("_IF6Main");
        private static readonly int ThresholdsId = Shader.PropertyToID("_IF6Thresholds");
        private static readonly int GradeId = Shader.PropertyToID("_IF6Grade");
        private static readonly int SlashId = Shader.PropertyToID("_IF6Slash");
        private static readonly int BurstId = Shader.PropertyToID("_IF6Burst");
        private static readonly int MotionId = Shader.PropertyToID("_IF6Motion");
        private static readonly int ScratchTexId = Shader.PropertyToID("_IF6ScratchTex");
        private static readonly int DarkColorId = Shader.PropertyToID("_IF6DarkColor");
        private static readonly int MidColorId = Shader.PropertyToID("_IF6MidColor");
        private static readonly int LightColorId = Shader.PropertyToID("_IF6LightColor");
        private Material material;
        private int passIndex;
        private BurstImpactOverrideState.ImpactFrame6Settings data;

        public Stage4ImpactFrameRenderPass(RenderPassEvent evt) => renderPassEvent = evt;

        public void SetupData(Material mat, int index, in BurstImpactOverrideState.ImpactFrame6Settings settings)
        {
            material = mat;
            passIndex = index;
            data = settings;
        }

        public override void Execute(ScriptableRenderContext context, ref RenderingData renderingData)
        {
            if (!material || passIndex < 0) return;
            ref readonly var d = ref data;
            var desc = renderingData.cameraData.cameraTargetDescriptor;
            float aspect = desc.width / (float)Mathf.Max(1, desc.height);
            Vector2 center = ProjectCenterUV(renderingData.cameraData.camera, d.useWorldOrigin, d.worldOrigin, d.fallbackCenterUV);
            material.SetVector(MainId, new Vector4(d.masterIntensity, aspect, center.x, center.y));
            material.SetVector(ThresholdsId, new Vector4(d.lowThreshold, d.highThreshold, d.edgeSoftness, d.twoToneOnly ? 1f : 0f));
            material.SetVector(GradeId, new Vector4(d.lumaContrast, d.thresholdBias, d.coreFocusBoost, d.edgeInkStrength));
            material.SetVector(SlashId, new Vector4(d.slashIntensity, d.slashCount, d.slashSharpness, d.slashSeed));
            material.SetVector(BurstId, new Vector4(d.slashMode, d.coreBurstRadius, d.coreBurstStrength, d.brushNoiseStrength));
            material.SetVector(MotionId, new Vector4(d.zoomPunch, d.jitterX, d.jitterY, d.scratchTexture ? 1f : 0f));
            material.SetTexture(ScratchTexId, d.scratchTexture ? d.scratchTexture : Texture2D.grayTexture);
            bool linear = QualitySettings.activeColorSpace == ColorSpace.Linear;
            material.SetVector(DarkColorId, linear ? d.darkColor.linear : d.darkColor);
            material.SetVector(MidColorId, linear ? d.midColor.linear : d.midColor);
            material.SetVector(LightColorId, linear ? d.lightColor.linear : d.lightColor);
            var cmd = CommandBufferPool.Get("Stage4ImpactFrame6");
            Blit(cmd, ref renderingData, material, passIndex);
            context.ExecuteCommandBuffer(cmd);
            cmd.Clear();
            CommandBufferPool.Release(cmd);
        }
    }

    public override void Create()
    {
        EnsureMaterial();
        collapsePass = new BurstSpaceCollapseRenderPass(RenderPassEvent.BeforeRenderingTransparents);
        rainPass?.Dispose();
        rainPass = new Stage3RainPass();
        pass = new BurstImpactRenderPass(injectionPoint);
        impactFramePass = new Stage4ImpactFrameRenderPass(RenderPassEvent.AfterRenderingPostProcessing);
        endExplosionFramesRenderPass = new Stage4EndExplosionFramesRenderPass(RenderPassEvent.AfterRenderingPostProcessing);
        endExposureRenderPass = new Stage4EndExposureRenderPass(injectionPoint);
    }

    public override void AddRenderPasses(ScriptableRenderer renderer, ref RenderingData renderingData)
    {
        if (pass == null || collapsePass == null) return;

        CameraType camType = renderingData.cameraData.cameraType;
        if (camType != CameraType.Game && (!renderInSceneView || camType != CameraType.SceneView))
        {
            return;
        }

        bool hasCollapse = TryResolveSpaceCollapseSettings(out BurstImpactOverrideState.SpaceCollapseSettings resolvedCollapse);
        bool hasCollapseWarp = hasCollapse && (
            Mathf.Abs(resolvedCollapse.pullStrength) > 0.0001f
            || Mathf.Abs(resolvedCollapse.swirlStrength) > 0.0001f
            || resolvedCollapse.rippleAmplitude > 0.0001f
        );
        bool hasCollapseOptics = hasCollapse && (
            resolvedCollapse.stretchBlurStrength > 0.0001f
            || resolvedCollapse.chromaticSplit > 0.0001f
            || resolvedCollapse.shakeAmplitude > 0.0001f
            || resolvedCollapse.vignetteStrength > 0.001f
        );
        bool hasImpact = TryResolveSettings(out BurstImpactOverrideState.Settings resolvedImpact);
        bool hasBlackHole = TryResolveBlackHoleSettings(out BurstImpactOverrideState.BlackHoleSettings resolvedBlackHole);
        bool hasMeteorPost = TryResolveMeteorPostSettings(out BurstImpactOverrideState.BlackHoleSettings resolvedMeteorPost);
        float rainAmount = hasMeteorPost ? resolvedMeteorPost.rainPostInfluence : 0f;
        bool separateRain = Stage3BackgroundRain.HasActiveRain && rainAmount < 1f;
        if (separateRain && rainAmount <= 0f)
        {
            rainPass.Setup(null, -1, 0f, injectionPoint);
            renderer.EnqueuePass(rainPass);
        }
        bool hasImpactFrame6 = TryResolveImpactFrame6Settings(out var resolvedImpactFrame6);
        bool hasEndExposure = TryResolveEndExposureSettings(out var resolvedEndExposure);
        bool hasEndFrames = TryResolveEndExplosionFramesSettings(out var resolvedEndFrames);
        if (!hasCollapseWarp && !hasCollapseOptics && !hasImpact && !hasBlackHole && !hasMeteorPost && !hasImpactFrame6 && !hasEndExposure && !hasEndFrames)
        {
            return;
        }

        EnsureMaterial();
        if (material == null) return;

        // 1. 纯背景空间几何扭曲：在透明层之前执行，绝不折弯任何透明特效
        if (hasCollapseWarp)
        {
            collapsePass.SetupData(material, resolvedCollapse);
            renderer.EnqueuePass(collapsePass);
        }

        // 2. 全屏光学与镜头后处理（含向心拖影/局部色散/蓄力微颤/冲击帧/黑洞爆发/陨石压境）：在透明层之后执行
        if (hasCollapseOptics || hasImpact || hasBlackHole || hasMeteorPost)
        {
            pass.renderPassEvent = injectionPoint;
            pass.SetupData(
                material,
                meteorPostMaterial != null ? meteorPostMaterial : material,
                hasCollapseOptics, resolvedCollapse,
                hasImpact, resolvedImpact,
                hasBlackHole, resolvedBlackHole,
                hasMeteorPost, resolvedMeteorPost);
            renderer.EnqueuePass(pass);
            // 同事件按入队顺序执行，复用刚上传的陨石后处理参数。
            if (separateRain && rainAmount > 0f)
            {
                rainPass.Setup(meteorPostMaterial, rainComposite, rainAmount, injectionPoint);
                renderer.EnqueuePass(rainPass);
            }
        }
        if (hasEndExposure && endExposurePass >= 0)
        {
            endExposureRenderPass.renderPassEvent = injectionPoint;
            endExposureRenderPass.SetupData(material, endExposurePass, resolvedEndExposure);
            renderer.EnqueuePass(endExposureRenderPass);
        }
        if (hasImpactFrame6 && impactFrame6Pass >= 0)
        {
            impactFramePass.SetupData(material, impactFrame6Pass, resolvedImpactFrame6);
            renderer.EnqueuePass(impactFramePass);
        }
        if (hasEndFrames && endExplosionFramesPass >= 0)
        {
            endExplosionFramesRenderPass.SetupData(material, endExplosionFramesPass, resolvedEndFrames);
            renderer.EnqueuePass(endExplosionFramesRenderPass);
        }
    }

    protected override void Dispose(bool disposing)
    {
        impactFramePass = null;
        endExplosionFramesRenderPass = null;
        endExplosionFramesPass = -1;
        endExposureRenderPass = null;
        endExposurePass = -1;
        impactFrame6Pass = -1;
        rainPass?.Dispose();
        collapsePass = null;
        pass = null;
        rainComposite = -1;

        CoreUtils.Destroy(material);
        material = null;

        CoreUtils.Destroy(meteorPostMaterial);
        meteorPostMaterial = null;
    }

    private void EnsureMaterial()
    {
        // Shader 热重载可能晚于材质创建，入队前重新查找上次缺失的 Pass。
        if (material != null && impactFrame6Pass < 0) impactFrame6Pass = material.FindPass("Stage4ImpactFrame6");
        if (material != null && endExposurePass < 0) endExposurePass = material.FindPass("Stage4EndExposure");
        if (material != null && endExplosionFramesPass < 0) endExplosionFramesPass = material.FindPass("Stage4EndExplosionFrames");
        if (meteorPostMaterial != null && rainComposite < 0) rainComposite = meteorPostMaterial.FindPass("Stage3RainComposite");
        if (material != null && meteorPostMaterial != null) return;

        Shader s = postProcessShader != null
            ? postProcessShader
            : Shader.Find("Hidden/Custom/URP/BurstImpactPostProcess");

        if (s != null)
        {
            if (material == null)
            {
                material = CoreUtils.CreateEngineMaterial(s);
                impactFrame6Pass = material.FindPass("Stage4ImpactFrame6");
                endExposurePass = material.FindPass("Stage4EndExposure");
                endExplosionFramesPass = material.FindPass("Stage4EndExplosionFrames");
            }
            if (meteorPostMaterial == null)
            {
                meteorPostMaterial = CoreUtils.CreateEngineMaterial(s);
                rainComposite = meteorPostMaterial.FindPass("Stage3RainComposite");
            }
        }
    }

    private bool TryResolveSettings(out BurstImpactOverrideState.Settings resolved)
    {
        // 快速路径：时间轴直驱且不读 Volume 样式时，直接跳过 VolumeManager.stack 查询
        if (BurstImpactOverrideState.HasActiveOverride)
        {
            BurstImpactOverrideState.Settings tl = BurstImpactOverrideState.Current;
            if (!tl.useVolumeStyle)
            {
                resolved = tl;
                if (resolved.scratchTexture == null)
                {
                    if (defaultScratchTexture != null)
                    {
                        resolved.scratchTexture = defaultScratchTexture;
                    }
                    else if (VolumeManager.instance != null)
                    {
                        var fallbackVol = VolumeManager.instance.stack.GetComponent<BurstImpactVolumeComponent>();
                        if (fallbackVol != null) resolved.scratchTexture = fallbackVol.scratchTexture.value;
                    }
                }
                return resolved.masterIntensity > 0.001f;
            }

            var volStyle = VolumeManager.instance != null
                ? VolumeManager.instance.stack.GetComponent<BurstImpactVolumeComponent>()
                : null;
            if (volStyle != null && volStyle.active)
            {
                resolved = BuildFromVolume(volStyle);
                resolved.masterIntensity = Mathf.Clamp01(tl.masterIntensity * (volStyle.intensity.overrideState ? volStyle.intensity.value : 1f));
                resolved.warpIntensity = Mathf.Clamp01(tl.warpIntensity * volStyle.warpIntensity.value);
                resolved.useTimelineClock = tl.useTimelineClock;
                resolved.timelineTime = tl.timelineTime;
                resolved.useWorldOrigin = tl.useWorldOrigin;
                resolved.worldOrigin = tl.worldOrigin;
                if (tl.scratchTexture != null) resolved.scratchTexture = tl.scratchTexture;
                return resolved.masterIntensity > 0.001f;
            }

            resolved = tl;
            if (resolved.scratchTexture == null) resolved.scratchTexture = defaultScratchTexture;
            return resolved.masterIntensity > 0.001f;
        }

        var vol = VolumeManager.instance != null
            ? VolumeManager.instance.stack.GetComponent<BurstImpactVolumeComponent>()
            : null;
        if (vol != null && vol.active && vol.IsActive())
        {
            resolved = BuildFromVolume(vol);
            return resolved.masterIntensity > 0.001f;
        }

        resolved = default;
        return false;
    }

    private bool TryResolveBlackHoleSettings(out BurstImpactOverrideState.BlackHoleSettings resolved)
    {
        if (BurstImpactOverrideState.HasActiveBlackHole)
        {
            resolved = BurstImpactOverrideState.CurrentBlackHole;
            if (resolved.tearScratchTexture == null && resolved.radialTearStrength > 0.0001f)
            {
                if (defaultScratchTexture != null)
                {
                    resolved.tearScratchTexture = defaultScratchTexture;
                }
                else if (VolumeManager.instance != null)
                {
                    var fallbackVol = VolumeManager.instance.stack.GetComponent<BurstImpactVolumeComponent>();
                    if (fallbackVol != null) resolved.tearScratchTexture = fallbackVol.scratchTexture.value;
                }
            }
            return true;
        }

        resolved = default;
        return false;
    }

    private static bool TryResolveMeteorPostSettings(out BurstImpactOverrideState.BlackHoleSettings resolved)
    {
        if (BurstImpactOverrideState.HasActiveMeteorPost)
        {
            resolved = BurstImpactOverrideState.CurrentMeteorPost;
            return true;
        }

        resolved = default;
        return false;
    }

    private static bool TryResolveSpaceCollapseSettings(out BurstImpactOverrideState.SpaceCollapseSettings resolved)
    {
        if (BurstImpactOverrideState.HasActiveSpaceCollapse)
        {
            resolved = BurstImpactOverrideState.CurrentSpaceCollapse;
            return true;
        }

        resolved = default;
        return false;
    }

    private BurstImpactOverrideState.Settings BuildFromVolume(BurstImpactVolumeComponent vol)
    {
        return new BurstImpactOverrideState.Settings
        {
            active = true,
            useVolumeStyle = true,
            masterIntensity = vol.intensity.value,
            warpIntensity = vol.warpIntensity.value,
            useTimelineClock = false,
            timelineTime = 0f,
            useWorldOrigin = false,
            fallbackCenterUV = vol.centerUV.value,
            scratchTexture = vol.scratchTexture.value != null ? vol.scratchTexture.value : defaultScratchTexture,
            radialWarpStrength = vol.radialWarpStrength.value,
            beamEdgeJagged = vol.beamEdgeJagged.value,
            angularTiling = vol.angularTiling.value,
            radialTiling = vol.radialTiling.value,
            spikeSharpness = vol.spikeSharpness.value,
            planarDirectionalMix = vol.planarDirectionalMix.value,
            innerProtectRadius = vol.innerProtectRadius.value,
            innerProtectSoftness = vol.innerProtectSoftness.value,
            radialBlurStrength = vol.radialBlurStrength.value,
            flickerFPS = vol.flickerFPS.value,
            chromaticSplit = vol.chromaticSplit.value,
            desaturate = vol.desaturate.value,
            contrast = vol.contrast.value,
            contrastPivot = vol.contrastPivot.value,
            exposure = vol.exposure.value,
            invertFlash = vol.invertFlash.value,
            coreFlashBoost = vol.coreFlashBoost.value,
            tintColor = vol.tintColor.value
        };
    }

    private static Vector2 ProjectCenterUV(Camera cam, bool useWorldOrigin, Vector3 worldOrigin, Vector2 fallbackUV)
    {
        if (useWorldOrigin && cam != null)
        {
            Vector3 vp = cam.WorldToViewportPoint(worldOrigin);
            if (vp.z > 0.001f)
            {
                return new Vector2(
                    Mathf.Clamp(vp.x, -0.5f, 1.5f),
                    Mathf.Clamp(vp.y, -0.5f, 1.5f)
                );
            }
        }
        return fallbackUV;
    }

    /// <summary>
    /// 在 BeforeRenderingTransparents 执行的纯背景空间几何扭曲 Pass（Pass 2）：
    /// 仅对不透明场景与天空盒施加引力拉扯、局部微旋与向心波纹（单次采样），完全不扭弯任何透明特效层。
    /// </summary>
    private sealed class BurstSpaceCollapseRenderPass : ScriptableRenderPass
    {
        private const string ProfilerTag = "BurstSpaceCollapseWarp";
        private static readonly ProfilingSampler Sampler = new ProfilingSampler(ProfilerTag);

        private static readonly int IdSCMain = Shader.PropertyToID("_SCMain");
        private static readonly int IdSCPull = Shader.PropertyToID("_SCPull");
        private static readonly int IdSCRipple = Shader.PropertyToID("_SCRipple");

        private Material material;
        private BurstImpactOverrideState.SpaceCollapseSettings collapseData;

        public BurstSpaceCollapseRenderPass(RenderPassEvent evt)
        {
            renderPassEvent = evt;
        }

        public void SetupData(Material mat, in BurstImpactOverrideState.SpaceCollapseSettings settings)
        {
            material = mat;
            collapseData = settings;
        }

        public override void Execute(ScriptableRenderContext context, ref RenderingData renderingData)
        {
            if (material == null) return;
            if (collapseData.masterIntensity <= 0.001f) return;

            Camera cam = renderingData.cameraData.camera;
            RenderTextureDescriptor camDesc = renderingData.cameraData.cameraTargetDescriptor;
            float aspect = camDesc.width / (float)Mathf.Max(camDesc.height, 1);
            float invAspect = 1f / Mathf.Max(aspect, 0.001f);

            Vector2 centerUV = ProjectCenterUV(cam, collapseData.useWorldOrigin, collapseData.worldOrigin, collapseData.fallbackCenterUV);

            float masterInt = Mathf.Clamp01(collapseData.masterIntensity);
            float radius = Mathf.Max(collapseData.collapseRadius, 0.06f);
            float invRadius = 1f / radius;
            float radiusSq = radius * radius;
            float tNow = collapseData.timelineTime;
            float rippleAmp = Mathf.Max(collapseData.rippleAmplitude, 0f) * masterInt;
            float ripplePhase = 0f;

            if (rippleAmp > 0.0001f)
            {
                ripplePhase = tNow * collapseData.rippleSpeed;
                if (collapseData.instabilityFlicker > 0.001f)
                {
                    float flickerRaw = Mathf.Sin(tNow * 67f) * 0.55f + Mathf.Cos(tNow * 113f + 0.9f) * 0.45f;
                    rippleAmp *= 1f + flickerRaw * Mathf.Clamp01(collapseData.instabilityFlicker) * 0.45f;
                }
            }

            const float bellPeak = 9.4814815f; // 256 / 27，CPU 预乘省去片元标量乘法
            material.SetVector(IdSCMain, new Vector4(masterInt, aspect, centerUV.x, centerUV.y));
            material.SetVector(IdSCPull, new Vector4(
                collapseData.pullStrength * masterInt * bellPeak,
                invRadius,
                collapseData.swirlStrength * masterInt,
                invAspect
            ));
            material.SetVector(IdSCRipple, new Vector4(
                rippleAmp * bellPeak,
                Mathf.Max(collapseData.rippleFrequency, 1f),
                ripplePhase,
                radiusSq
            ));

            CommandBuffer cmd = CommandBufferPool.Get(ProfilerTag);
            using (new ProfilingScope(cmd, Sampler))
            {
                Blit(cmd, ref renderingData, material, 2);
            }

            context.ExecuteCommandBuffer(cmd);
            cmd.Clear();
            CommandBufferPool.Release(cmd);
        }

    }

    private sealed class BurstImpactRenderPass : ScriptableRenderPass
    {
        private const string ProfilerTag = "BurstImpactPostProcess";
        private static readonly ProfilingSampler Sampler = new ProfilingSampler(ProfilerTag);

        private static readonly int IdScratchTex = Shader.PropertyToID("_ScratchTex");
        private static readonly int IdImpactMain = Shader.PropertyToID("_ImpactMain");
        private static readonly int IdWarpParams = Shader.PropertyToID("_WarpParams");
        private static readonly int IdWarpExtra = Shader.PropertyToID("_WarpExtra");
        private static readonly int IdMotionParams = Shader.PropertyToID("_MotionParams");
        private static readonly int IdColorParams = Shader.PropertyToID("_ColorParams");
        private static readonly int IdFlashParams = Shader.PropertyToID("_FlashParams");
        private static readonly int IdImpactTint = Shader.PropertyToID("_ImpactTint");

        private static readonly int IdBHScratchTex = Shader.PropertyToID("_BHScratchTex");
        private static readonly int IdBHMain = Shader.PropertyToID("_BHMain");
        private static readonly int IdBHMotion = Shader.PropertyToID("_BHMotion");
        private static readonly int IdBHProtect = Shader.PropertyToID("_BHProtect");
        private static readonly int IdBHVignette = Shader.PropertyToID("_BHVignette");
        private static readonly int IdBHFlash = Shader.PropertyToID("_BHFlash");
        private static readonly int IdBHHeat = Shader.PropertyToID("_BHHeat");
        private static readonly int IdBHTear = Shader.PropertyToID("_BHTear");
        private static readonly int IdBHTearUV = Shader.PropertyToID("_BHTearUV");
        private static readonly int IdBHGradeMul = Shader.PropertyToID("_BHGradeMul");
        private static readonly int IdBHVignetteColor = Shader.PropertyToID("_BHVignetteColor");
        private static readonly int IdBHWarmColor = Shader.PropertyToID("_BHWarmColor");

        private static readonly int IdSCOptMain = Shader.PropertyToID("_SCOptMain");
        private static readonly int IdSCOptParams = Shader.PropertyToID("_SCOptParams");
        private static readonly int IdSCOptShake = Shader.PropertyToID("_SCOptShake");
        private static readonly int IdSCOptColor = Shader.PropertyToID("_SCOptColor");

        private Material material;
        private Material meteorMaterial;
        private bool runCollapseOptics;
        private BurstImpactOverrideState.SpaceCollapseSettings collapseOpticsData;
        private bool runImpact;
        private BurstImpactOverrideState.Settings impactData;
        private bool runBlackHole;
        private BurstImpactOverrideState.BlackHoleSettings blackHoleData;
        private bool runMeteorPost;
        private BurstImpactOverrideState.BlackHoleSettings meteorPostData;

        public BurstImpactRenderPass(RenderPassEvent evt)
        {
            renderPassEvent = evt;
        }

        public void SetupData(
            Material mat,
            Material meteorMat,
            bool enableCollapseOptics,
            in BurstImpactOverrideState.SpaceCollapseSettings collapseSettings,
            bool enableImpact,
            in BurstImpactOverrideState.Settings impactSettings,
            bool enableBlackHole,
            in BurstImpactOverrideState.BlackHoleSettings bhSettings,
            bool enableMeteorPost,
            in BurstImpactOverrideState.BlackHoleSettings mpSettings)
        {
            material = mat;
            meteorMaterial = meteorMat;
            runCollapseOptics = enableCollapseOptics;
            collapseOpticsData = collapseSettings;
            runImpact = enableImpact;
            impactData = impactSettings;
            runBlackHole = enableBlackHole;
            blackHoleData = bhSettings;
            runMeteorPost = enableMeteorPost;
            meteorPostData = mpSettings;
        }

        public override void Execute(ScriptableRenderContext context, ref RenderingData renderingData)
        {
            if (material == null) return;

            bool doCollapseOptics = runCollapseOptics && collapseOpticsData.masterIntensity > 0.001f;
            bool doImpact = runImpact && impactData.masterIntensity > 0.001f;
            bool doBlackHole = runBlackHole && (blackHoleData.masterIntensity > 0.001f || blackHoleData.warmSurgeIntensity > 0.001f);
            bool doMeteorPost = runMeteorPost && (meteorPostData.masterIntensity > 0.001f || meteorPostData.warmSurgeIntensity > 0.001f);
            if (!doCollapseOptics && !doImpact && !doBlackHole && !doMeteorPost) return;

            Camera cam = renderingData.cameraData.camera;
            RenderTextureDescriptor camDesc = renderingData.cameraData.cameraTargetDescriptor;
            float aspect = camDesc.width / (float)Mathf.Max(camDesc.height, 1);
            float invAspect = 1f / Mathf.Max(aspect, 0.001f);

            if (doCollapseOptics) UploadCollapseOpticsUniforms(cam, aspect, invAspect);
            if (doImpact) UploadImpactUniforms(cam, aspect, invAspect);
            if (doBlackHole) UploadBlackHoleUniforms(material, blackHoleData, cam, aspect, invAspect);
            if (doMeteorPost) UploadBlackHoleUniforms(meteorMaterial != null ? meteorMaterial : material, meteorPostData, cam, aspect, invAspect);

            CommandBuffer cmd = CommandBufferPool.Get(ProfilerTag);
            using (new ProfilingScope(cmd, Sampler))
            {
                // 每次 Blit 后 URP 交换前后缓冲，下一次从当前相机颜色读取。
                if (doCollapseOptics) Blit(cmd, ref renderingData, material, 3);
                if (doImpact) Blit(cmd, ref renderingData, material, 0);
                if (doBlackHole) Blit(cmd, ref renderingData, material, 1);
                if (doMeteorPost) Blit(cmd, ref renderingData, meteorMaterial != null ? meteorMaterial : material, 1);
            }

            context.ExecuteCommandBuffer(cmd);
            cmd.Clear();
            CommandBufferPool.Release(cmd);
        }

        private void UploadCollapseOpticsUniforms(Camera cam, float aspect, float invAspect)
        {
            Vector2 centerUV = ProjectCenterUV(cam, collapseOpticsData.useWorldOrigin, collapseOpticsData.worldOrigin, collapseOpticsData.fallbackCenterUV);

            float masterInt = Mathf.Clamp01(collapseOpticsData.masterIntensity);
            float radius = Mathf.Max(collapseOpticsData.collapseRadius, 0.06f);
            float invRadius = 1f / radius;
            float invTrailRadius = invRadius * 0.72f;
            float trailMaxR = radius / 0.72f;
            float trailMaxR2 = trailMaxR * trailMaxR;
            float tNow = collapseOpticsData.timelineTime;

            float chromSplit = Mathf.Max(collapseOpticsData.chromaticSplit, 0f) * masterInt;
            if (chromSplit > 0.0001f && collapseOpticsData.instabilityFlicker > 0.001f)
            {
                float flickerRaw = Mathf.Sin(tNow * 67f) * 0.55f + Mathf.Cos(tNow * 113f + 0.9f) * 0.45f;
                chromSplit *= 1f + flickerRaw * Mathf.Clamp01(collapseOpticsData.instabilityFlicker) * 0.45f;
            }

            float shakeX = 0f;
            float shakeY = 0f;
            if (collapseOpticsData.shakeAmplitude > 0.0001f)
            {
                float tremorEnv = masterInt * masterInt;
                float sFreq = Mathf.Max(collapseOpticsData.shakeFrequency, 1f);
                shakeX = (Mathf.Sin(tNow * sFreq) * 0.60f + Mathf.Cos(tNow * sFreq * 1.67f + 1.3f) * 0.40f) * collapseOpticsData.shakeAmplitude * tremorEnv * invAspect;
                shakeY = (Mathf.Cos(tNow * sFreq * 1.23f + 0.5f) * 0.60f + Mathf.Sin(tNow * sFreq * 2.09f + 2.1f) * 0.40f) * collapseOpticsData.shakeAmplitude * tremorEnv;
            }

            const float trailPeak = 6.75f;     // 27 / 4，CPU 预乘省去片元标量乘法
            const float bellPeak = 9.4814815f; // 256 / 27
            material.SetVector(IdSCOptMain, new Vector4(invRadius, aspect, centerUV.x, centerUV.y));
            material.SetVector(IdSCOptParams, new Vector4(
                Mathf.Max(collapseOpticsData.stretchBlurStrength, 0f) * masterInt * trailPeak,
                chromSplit * bellPeak,
                Mathf.Clamp01(collapseOpticsData.vignetteStrength) * masterInt,
                0f
            ));
            material.SetVector(IdSCOptShake, new Vector4(shakeX, shakeY, trailMaxR2, invTrailRadius));
            material.SetColor(IdSCOptColor, collapseOpticsData.vignetteTint);
        }

        private void UploadImpactUniforms(Camera cam, float aspect, float invAspect)
        {
            Vector2 centerUV = ProjectCenterUV(cam, impactData.useWorldOrigin, impactData.worldOrigin, impactData.fallbackCenterUV);

            float jitterU = 0f;
            float jitterV = 0f;
            if (impactData.flickerFPS > 0.5f)
            {
                float tNow = impactData.useTimelineClock
                    ? impactData.timelineTime
                    : (Application.isPlaying ? Time.unscaledTime : Time.realtimeSinceStartup);
                float stepId = Mathf.Floor(tNow * impactData.flickerFPS);
                jitterU = Mathf.Repeat(stepId * 0.3713f, 1f);
                jitterV = Mathf.Repeat(stepId * 0.6197f, 1f);
            }

            float masterInt = Mathf.Clamp01(impactData.masterIntensity);
            float warpInt = Mathf.Clamp01(impactData.warpIntensity);
            float angularTile = Mathf.Max(Mathf.Round(impactData.angularTiling), 1f);
            float innerProtectR = Mathf.Max(impactData.innerProtectRadius, 0f);
            float invInnerSoft = 1f / Mathf.Max(impactData.innerProtectSoftness, 0.01f);
            bool hasTex = impactData.scratchTexture != null;

            float contrast = Mathf.Max(impactData.contrast, 0.1f);
            float pivot = Mathf.Clamp01(impactData.contrastPivot);
            float exposure = Mathf.Max(impactData.exposure, 0.05f);
            float gradeScale = contrast * exposure;
            float gradeBias = pivot * (1f - contrast) * exposure;

            material.SetTexture(IdScratchTex, hasTex ? impactData.scratchTexture : Texture2D.grayTexture);
            material.SetVector(IdImpactMain, new Vector4(masterInt, warpInt, centerUV.x, centerUV.y));
            material.SetVector(IdWarpParams, new Vector4(
                impactData.radialWarpStrength * warpInt,
                impactData.beamEdgeJagged * warpInt,
                angularTile,
                Mathf.Max(impactData.radialTiling, 0.1f)
            ));
            material.SetVector(IdWarpExtra, new Vector4(
                Mathf.Max(impactData.spikeSharpness, 0.25f),
                Mathf.Clamp01(impactData.planarDirectionalMix),
                invInnerSoft,
                -innerProtectR * invInnerSoft
            ));
            material.SetVector(IdMotionParams, new Vector4(
                Mathf.Max(impactData.radialBlurStrength, 0f) * warpInt,
                jitterU,
                jitterV,
                hasTex ? 1f : 0f
            ));
            material.SetVector(IdColorParams, new Vector4(
                Mathf.Clamp01(impactData.desaturate),
                gradeScale,
                gradeBias,
                aspect
            ));
            material.SetVector(IdFlashParams, new Vector4(
                Mathf.Clamp01(impactData.invertFlash),
                Mathf.Max(impactData.coreFlashBoost, 0f),
                Mathf.Max(impactData.chromaticSplit, 0f) * warpInt,
                invAspect
            ));
            material.SetColor(IdImpactTint, impactData.tintColor);
        }

        private static void UploadBlackHoleUniforms(Material targetMat, in BurstImpactOverrideState.BlackHoleSettings data, Camera cam, float aspect, float invAspect)
        {
            Vector2 centerUV = ProjectCenterUV(cam, data.useWorldOrigin, data.worldOrigin, data.fallbackCenterUV);

            float masterInt = Mathf.Clamp01(data.masterIntensity);
            float warmInt = Mathf.Clamp01(data.warmSurgeIntensity);
            float u = Mathf.Clamp01(data.normalizedTime);
            float tNow = data.timelineTime;

            // #4 高频微震（前 0.18s 爆发震动后指数衰减，完全跟随时间轴可回放可慢放）
            float shakeEnv = Mathf.Exp(-u * Mathf.Max(data.shakeDecay, 0.5f)) * masterInt;
            float freq = Mathf.Max(data.shakeFrequency, 1f);
            float shakeX = (Mathf.Sin(tNow * freq) * 0.62f + Mathf.Cos(tNow * freq * 1.73f + 1.1f) * 0.38f) * data.shakeAmplitude * shakeEnv * invAspect;
            float shakeY = (Mathf.Cos(tNow * freq * 1.29f + 0.7f) * 0.62f + Mathf.Sin(tNow * freq * 2.11f + 2.3f) * 0.38f) * data.shakeAmplitude * shakeEnv;

            // #4 二段式广角脉冲：初现 0~14% 微幅向内引力吸扯 -> 10~72% 爆发广角向外扑面推开 -> 柔顺复原
            float pinchBeat = Mathf.Sin(Mathf.Clamp01(u / 0.14f) * Mathf.PI) * -0.40f;
            float pushRaw = Mathf.Sin(Mathf.Clamp01((u - 0.10f) / 0.62f) * Mathf.PI);
            float lensPunch = (pinchBeat + pushRaw * pushRaw) * data.lensPunchStrength * masterInt;

            float protectR = Mathf.Max(data.innerProtectRadius, 0f);
            float invProtectSoft = 1f / Mathf.Max(data.innerProtectSoftness, 0.01f);
            float vigStart = Mathf.Max(data.vignetteStart, 0f);
            float invVigSpan = 1f / Mathf.Max(data.vignetteSoftness, 0.02f);

            float exposureMul = 1f + Mathf.Max(data.exposureBoost, 0f) * warmInt;
            float warmWashAmt = Mathf.Max(data.warmWashIntensity, 0f) * warmInt;
            float coreGlowAmt = Mathf.Max(data.coreGlowBoost, 0f) * warmInt;
            float warmTintMix = warmWashAmt > 0.001f ? Mathf.Clamp01(warmWashAmt * 0.55f) : 0f;

            // 将全屏统一的曝光增益与暖金染色在 CPU 合并成单个线性空间乘子（严格匹配 GPU 颜色空间）
            Color warmLin = QualitySettings.activeColorSpace == ColorSpace.Linear
                ? data.warmWashColor.linear
                : data.warmWashColor;
            Vector4 gradeMul = new Vector4(
                exposureMul * Mathf.Lerp(1f, warmLin.r, warmTintMix),
                exposureMul * Mathf.Lerp(1f, warmLin.g, warmTintMix),
                exposureMul * Mathf.Lerp(1f, warmLin.b, warmTintMix),
                1f
            );

            float tearStrength = Mathf.Max(data.radialTearStrength, 0f) * masterInt * 1.4f;
            float tearAngularTile = Mathf.Max(Mathf.Round(data.tearAngularTiling), 1f);
            float tearSharpness = Mathf.Clamp01(data.tearSharpness);
            bool hasTearTex = data.tearScratchTexture != null;
            float tearJitterU = 0f;
            float tearJitterV = 0f;
            if (tearStrength > 0.0001f && data.tearFlickerFPS > 0.5f)
            {
                float stepId = Mathf.Floor(tNow * data.tearFlickerFPS);
                tearJitterU = Mathf.Repeat(stepId * 0.3713f, 1f);
                tearJitterV = Mathf.Repeat(stepId * 0.6197f, 1f);
            }

            float heatHazeAmt = Mathf.Max(data.heatHazeStrength, 0f) * masterInt;
            float heatWaveFreq = Mathf.Max(data.heatWaveFrequency, 2f);
            float heatTimePhase = tNow * Mathf.Max(data.heatWaveSpeed, 0f);
            float heatLocalFocus = Mathf.Clamp01(data.heatLocalFocus);
            float contrastBoost = Mathf.Max(data.contrastBoost, 0f) * warmInt;
            float flareAmt = Mathf.Max(data.anamorphicFlareStrength, 0f) * warmInt;
            float grainAmt = Mathf.Max(data.filmGrainStrength, 0f) * masterInt;
            float grainSeed = Mathf.Floor(tNow * 24f) * 19.37f;

            targetMat.SetTexture(IdBHScratchTex, hasTearTex ? data.tearScratchTexture : Texture2D.grayTexture);
            targetMat.SetVector(IdBHMain, new Vector4(masterInt, aspect, centerUV.x, centerUV.y));
            targetMat.SetVector(IdBHMotion, new Vector4(
                shakeX,
                shakeY,
                lensPunch,
                Mathf.Max(data.radialBlurStrength, 0f) * masterInt
            ));
            targetMat.SetVector(IdBHProtect, new Vector4(
                invProtectSoft,
                -protectR * invProtectSoft,
                Mathf.Max(data.chromaticSplit, 0f) * masterInt,
                grainSeed
            ));
            targetMat.SetVector(IdBHVignette, new Vector4(
                Mathf.Clamp01(data.vignetteStrength) * masterInt,
                invVigSpan,
                -vigStart * invVigSpan,
                contrastBoost
            ));
            targetMat.SetVector(IdBHFlash, new Vector4(
                warmWashAmt,
                coreGlowAmt,
                flareAmt,
                grainAmt
            ));
            targetMat.SetVector(IdBHHeat, new Vector4(
                heatHazeAmt,
                heatWaveFreq,
                heatTimePhase,
                heatLocalFocus
            ));
            targetMat.SetVector(IdBHTear, new Vector4(
                tearStrength,
                tearAngularTile,
                tearSharpness,
                hasTearTex ? 1f : 0f
            ));
            targetMat.SetVector(IdBHTearUV, new Vector4(
                1.85f,
                tearJitterU,
                tearJitterV,
                0f
            ));
            targetMat.SetVector(IdBHGradeMul, gradeMul);
            targetMat.SetColor(IdBHVignetteColor, data.vignetteColor);
            targetMat.SetColor(IdBHWarmColor, data.warmWashColor);
        }

    }
}
