using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

public class GlobalFogRendererFeature : ScriptableRendererFeature
{
    public const uint FogRenderingLayerMask = 1u << 17; // Rendering Layer 17 = FogVolume

    private static readonly int ForcedInvisibleId = Shader.PropertyToID("_ForcedInvisible");
    private static readonly int DistantCachedId = Shader.PropertyToID("_GlobalFogDistantCached");
    private static readonly int UseTransparentDepthId = Shader.PropertyToID("_GlobalFogUseTransparentDepth");
    private static readonly int DownsampledDepthId = Shader.PropertyToID("_GlobalFogDownsampledDepth");
    private static readonly int DownsampledDepthTexelSizeId = Shader.PropertyToID("_GlobalFogDownsampledDepth_TexelSize");
    private static readonly int DownscalingEdgeDepthThresholdId = Shader.PropertyToID("_DownscalingEdgeDepthThreshold");
    private static readonly int BlurScaleId = Shader.PropertyToID("_BlurScale");
    private static readonly int BlurEdgeDepthThresholdId = Shader.PropertyToID("_BlurEdgeDepthThreshold");
    private static readonly int PostDitherStrengthId = Shader.PropertyToID("_PostDitherStrength");
    private static readonly int BlueNoiseId = Shader.PropertyToID("_BlueNoise");
    public static RenderTexture ActiveFogTex { get; private set; }
    public static Camera ActiveFogCam { get; private set; }



    [System.Serializable]
    private class FeatureSettings
    {
        [InspectorName("执行时机")]
        public RenderPassEvent renderPassEvent = RenderPassEvent.BeforeRenderingTransparents;

        [InspectorName("雾体所在层")]
        public LayerMask fogLayerMask = -1;

        [InspectorName("允许执行的相机层")]
        public LayerMask cameraLayerMask = -1;

        [InspectorName("忽略反射相机")]
        public bool ignoreReflectionCameras = true;
    }

    [SerializeField]
    private FeatureSettings settings = new FeatureSettings();

    private GlobalFogRenderPass renderPass;
    private GlobalFogTransparentDepthPass transparentDepthPass;
    private DistantFogCachePass distantFogPass;
    private Material compositeMaterial;

    private class DistantFogCachePass : ScriptableRenderPass
    {
        private readonly Material composite;
        private readonly int compositePassIndex;
        private RTHandle cache;
        private GlobalVolumetricFog fog, cachedFog;
        private Camera cachedCamera;
        private Vector3 cachedPosition;
        private Quaternion cachedRotation;
        private Matrix4x4 cachedProjection;
        private int lastRefreshFrame = -1;

        public DistantFogCachePass(Shader shader,int compositePass)
        {
            composite = CoreUtils.CreateEngineMaterial(shader);
            compositePassIndex = compositePass;
            renderPassEvent = RenderPassEvent.BeforeRenderingTransparents;
            ConfigureInput(ScriptableRenderPassInput.Depth);
        }

        public void Setup(GlobalVolumetricFog source)
        {
            fog = source;
        }

        public override void Execute(ScriptableRenderContext context,ref RenderingData renderingData)
        {
            if (fog == null) return;

            Camera camera = renderingData.cameraData.camera;
            RenderTextureDescriptor descriptor = renderingData.cameraData.cameraTargetDescriptor;
            descriptor.colorFormat = RenderTextureFormat.ARGBHalf;
            descriptor.depthBufferBits = 0;
            descriptor.msaaSamples = 1;
            descriptor.bindMS = false;
            descriptor.useMipMap = false;
            descriptor.autoGenerateMips = false;
            bool recreated = RenderingUtils.ReAllocateIfNeeded(ref cache,descriptor,FilterMode.Bilinear,TextureWrapMode.Clamp,name:"_GlobalDistantFogCache");

            int frame = Time.frameCount;
            Transform cameraTransform = camera.transform;
            Vector3 position = cameraTransform.position;
            Quaternion rotation = cameraTransform.rotation;
            Matrix4x4 projection = camera.nonJitteredProjectionMatrix;
            bool cameraCut = (position - cachedPosition).sqrMagnitude > 4.0f || Quaternion.Angle(rotation,cachedRotation) > 2.0f;
            bool refresh = recreated || cachedCamera != camera || cachedFog != fog || frame - lastRefreshFrame >= 3 ||
                           lastRefreshFrame < 0 || !cachedProjection.Equals(projection) || cameraCut;

            CommandBuffer cmd = CommandBufferPool.Get(refresh ? "Distant Fog Refresh and Composite" : "Distant Fog Cached Composite");
            if (refresh)
            {
                CoreUtils.SetRenderTarget(cmd,cache,ClearFlag.Color,Color.clear);
                if (!fog.DrawDistantFogToCache(cmd))
                {
                    lastRefreshFrame = -1;
                    CommandBufferPool.Release(cmd);
                    return;
                }
                cachedCamera = camera;
                cachedFog = fog;
                cachedPosition = position;
                cachedRotation = rotation;
                cachedProjection = projection;
                lastRefreshFrame = frame;
            }

            ScriptableRenderer renderer = renderingData.cameraData.renderer;
            Blitter.BlitCameraTexture(cmd,cache,renderer.cameraColorTargetHandle,composite,compositePassIndex);
            CoreUtils.SetRenderTarget(cmd,renderer.cameraColorTargetHandle,renderer.cameraDepthTargetHandle);
            cmd.SetGlobalInt(DistantCachedId,1); // 隐藏本相机透明队列里的直接绘制
            context.ExecuteCommandBuffer(cmd);
            CommandBufferPool.Release(cmd);
        }

        public override void OnCameraCleanup(CommandBuffer cmd)
        {
            cmd.SetGlobalInt(DistantCachedId,0);
        }

        public void Dispose()
        {
            cache?.Release();
            cache = null;
            CoreUtils.Destroy(composite);
        }
    }

    private class GlobalFogTransparentDepthPass : ScriptableRenderPass
    {
        private static readonly int TransparentDepthId = Shader.PropertyToID("_GlobalFogTransparentDepth");
        private readonly ShaderTagId shaderTag = new ShaderTagId("GlobalFogTransparentDepth");
        private readonly List<RendererList> rendererLists = new List<RendererList>(1);
        private RTHandle transparentDepth;
        private int layerMask;

        public void Setup(int mask,RenderPassEvent fogEvent)
        {
            layerMask = mask;
            ConfigureInput(ScriptableRenderPassInput.Depth); // 让 URP 在水面和远景雾绘制前准备本帧不透明深度。
            renderPassEvent = (RenderPassEvent)Mathf.Min((int)fogEvent,(int)RenderPassEvent.BeforeRenderingTransparents - 1); // 远景雾也读当前相机本帧的深度
        }

        public override void Execute(ScriptableRenderContext context,ref RenderingData renderingData)
        {
            DrawingSettings drawing = CreateDrawingSettings(shaderTag,ref renderingData,SortingCriteria.CommonTransparent);
            FilteringSettings filtering = new FilteringSettings(RenderQueueRange.transparent,layerMask);
            RendererListParams parameters = new RendererListParams(renderingData.cullResults,drawing,filtering);
            RendererList rendererList = context.CreateRendererList(ref parameters);
            if (rendererList.isValid)
            {
                rendererLists.Add(rendererList);
                context.PrepareRendererListsAsync(rendererLists);
                rendererLists.Clear();
                if (context.QueryRendererListStatus(rendererList) == RendererListStatus.kRendererListEmpty) return;
            }

            RenderTextureDescriptor descriptor = renderingData.cameraData.cameraTargetDescriptor;
            descriptor.width = Mathf.Max(1,descriptor.width / 2);
            descriptor.height = Mathf.Max(1,descriptor.height / 2);
            descriptor.colorFormat = RenderTextureFormat.RFloat;
            descriptor.depthBufferBits = 0;
            descriptor.msaaSamples = 1;
            descriptor.sRGB = false;
            descriptor.useMipMap = false;
            descriptor.autoGenerateMips = false;
            RenderingUtils.ReAllocateIfNeeded(ref transparentDepth,descriptor,FilterMode.Point,TextureWrapMode.Clamp,name:"_GlobalFogTransparentDepth");

            CommandBuffer cmd = CommandBufferPool.Get("Global Fog Transparent Depth");
            float farRawDepth = SystemInfo.usesReversedZBuffer ? 0f : 1f;
            CoreUtils.SetRenderTarget(cmd,transparentDepth,ClearFlag.Color,new Color(farRawDepth,0f,0f,1f)); // 深度值写在 R 通道
            if (rendererList.isValid) cmd.DrawRendererList(rendererList);
            else
            {
                context.ExecuteCommandBuffer(cmd);
                cmd.Clear();
                context.DrawRenderers(renderingData.cullResults,ref drawing,ref filtering);
            }

            cmd.SetGlobalTexture(TransparentDepthId,transparentDepth.nameID);
            cmd.SetGlobalInt(UseTransparentDepthId,1);
            ScriptableRenderer renderer = renderingData.cameraData.renderer;
            CoreUtils.SetRenderTarget(cmd,renderer.cameraColorTargetHandle,renderer.cameraDepthTargetHandle);
            context.ExecuteCommandBuffer(cmd);
            CommandBufferPool.Release(cmd);
        }

        public override void OnCameraCleanup(CommandBuffer cmd)
        {
            cmd.SetGlobalInt(UseTransparentDepthId,0);
        }

        public void Dispose()
        {
            transparentDepth?.Release();
            transparentDepth = null;
        }
    }

    private class GlobalFogRenderPass : ScriptableRenderPass
    {   
        private readonly ShaderTagId fogShaderTag = new ShaderTagId("UniversalForward");

        private RTHandle lightBuffer;
        private RTHandle downsampledDepth;
        private RTHandle blurTexture;
        private RTHandle blurTexture2;
        private readonly Material compositeMaterial;

        private readonly int compositePassIndex;
        private readonly int downscaleDepthPassIndex;
        private readonly int depthAwareUpscalingPassIndex;
        private readonly int blurHorizontalPassIndex;
        private readonly int blurVerticalPassIndex;
        private readonly int blurVerticalAndBlendPassIndex;
        private readonly int blurVerticalFinalPassIndex;

        private bool usesDownscaling;
        private bool usesBlur;

        private FeatureSettings settings;
        private GlobalFogManager manager;

        public GlobalFogRenderPass(Material compositeMaterial,int compositePassIndex,int downscaleDepthPassIndex,int depthAwareUpscalingPassIndex,int blurHorizontalPassIndex,int blurVerticalPassIndex,int blurVerticalAndBlendPassIndex,int blurVerticalFinalPassIndex)
        {
            this.compositeMaterial = compositeMaterial;
            this.compositePassIndex = compositePassIndex;
            this.downscaleDepthPassIndex = downscaleDepthPassIndex;
            this.depthAwareUpscalingPassIndex = depthAwareUpscalingPassIndex;
            this.blurHorizontalPassIndex = blurHorizontalPassIndex;
            this.blurVerticalPassIndex = blurVerticalPassIndex;
            this.blurVerticalAndBlendPassIndex = blurVerticalAndBlendPassIndex;
            this.blurVerticalFinalPassIndex = blurVerticalFinalPassIndex;
        }

        public void Setup(FeatureSettings currentSettings,GlobalFogManager currentManager)
        {
            settings = currentSettings;
            manager = currentManager;
            renderPassEvent = settings.renderPassEvent;
        }
        public override void OnCameraSetup(CommandBuffer cmd,ref RenderingData renderingData)
        {   
            
            RenderTextureDescriptor cameraDescriptor = renderingData.cameraData.cameraTargetDescriptor;
            RenderTextureDescriptor lightBufferDescriptor = cameraDescriptor;
            
            usesDownscaling = manager.Downscaling > 1f;
            usesBlur = manager.BlurPasses > 0;
            cmd.SetGlobalInt(UseTransparentDepthId,0);
            cmd.SetGlobalInt(DistantCachedId,0);
            cmd.SetGlobalInt(ForcedInvisibleId,1); // 先禁止FogCube进入普通透明阶段，只允许Renderer Feature手动画
            //--------------------Light Buffer--------------------
            if(usesDownscaling)
            {
                lightBufferDescriptor.width = GetScaledSize(cameraDescriptor.width,manager.Downscaling);
                lightBufferDescriptor.height = GetScaledSize(cameraDescriptor.height,manager.Downscaling);
            }

            lightBufferDescriptor.colorFormat = manager.BlurHdr ? RenderTextureFormat.ARGBHalf : RenderTextureFormat.ARGB32; // HDR雾必须使用Half避免高亮截断
            lightBufferDescriptor.depthBufferBits = 0;
            lightBufferDescriptor.msaaSamples = 1;
            lightBufferDescriptor.useMipMap = false;
            lightBufferDescriptor.autoGenerateMips = false;

            RenderingUtils.ReAllocateIfNeeded(ref lightBuffer,lightBufferDescriptor,
                FilterMode.Bilinear,TextureWrapMode.Clamp,name:"_GlobalFogLightBuffer");
            
            //--------------------Downsampled Depth--------------------
            if(usesDownscaling)
            {
                RenderTextureDescriptor depthDescriptor = cameraDescriptor;
                depthDescriptor.width = GetScaledSize(cameraDescriptor.width,manager.Downscaling);
                depthDescriptor.height = GetScaledSize(cameraDescriptor.height,manager.Downscaling);
                depthDescriptor.colorFormat = RenderTextureFormat.RFloat;
                depthDescriptor.depthBufferBits = 0;
                depthDescriptor.msaaSamples = 1;
                depthDescriptor.sRGB = false;
                depthDescriptor.useMipMap = false;
                depthDescriptor.autoGenerateMips = false;

                RenderingUtils.ReAllocateIfNeeded(ref downsampledDepth,depthDescriptor,FilterMode.Point,TextureWrapMode.Clamp,name:"_GlobalFogDownsampledDepth");

                cmd.SetGlobalVector(DownsampledDepthTexelSizeId,new Vector4(1f / depthDescriptor.width,1f / depthDescriptor.height,depthDescriptor.width,depthDescriptor.height));
            }
            else
            {
                downsampledDepth?.Release();
                downsampledDepth = null;
            }

            //--------------------Blur Buffer--------------------
            if(usesBlur)
            {
                RenderTextureDescriptor blurDescriptor = cameraDescriptor;
                blurDescriptor.width = GetScaledSize(cameraDescriptor.width,manager.BlurDownscaling);
                blurDescriptor.height = GetScaledSize(cameraDescriptor.height,manager.BlurDownscaling);
                blurDescriptor.colorFormat = manager.BlurHdr ? RenderTextureFormat.ARGBHalf : RenderTextureFormat.ARGB32;
                blurDescriptor.depthBufferBits = 0;
                blurDescriptor.msaaSamples = 1;
                blurDescriptor.useMipMap = false;
                blurDescriptor.autoGenerateMips = false;
                blurDescriptor.enableRandomWrite = false;

                RenderingUtils.ReAllocateIfNeeded(ref blurTexture,blurDescriptor,FilterMode.Bilinear,TextureWrapMode.Clamp,name:"_GlobalFogBlurTexture");
                RenderingUtils.ReAllocateIfNeeded(ref blurTexture2,blurDescriptor,FilterMode.Bilinear,TextureWrapMode.Clamp,name:"_GlobalFogBlurTexture2");
            }
            else
            {
                blurTexture?.Release();
                blurTexture = null;
                blurTexture2?.Release();
                blurTexture2 = null;
            }

            ConfigureTarget(lightBuffer);
            ConfigureClear(ClearFlag.Color,Color.clear);
            ConfigureInput(ScriptableRenderPassInput.Depth);
        }

        public override void Execute(ScriptableRenderContext context,ref RenderingData renderingData)
        {
            CommandBuffer cmd = CommandBufferPool.Get("Global Fog LightBuffer");
            //--------------------Fog Renderer--------------------
            cmd.SetGlobalInt(ForcedInvisibleId,0); // Renderer Feature手动画Fog时允许Shader输出
            context.ExecuteCommandBuffer(cmd);
            cmd.Clear();

            SortingCriteria sortingCriteria = SortingCriteria.CommonTransparent;
            DrawingSettings drawingSettings = CreateDrawingSettings(fogShaderTag,ref renderingData,sortingCriteria);

            FilteringSettings filteringSettings = new FilteringSettings(RenderQueueRange.transparent);
            filteringSettings.layerMask = settings.fogLayerMask;
            filteringSettings.renderingLayerMask = FogRenderingLayerMask;

            context.DrawRenderers(renderingData.cullResults,ref drawingSettings,ref filteringSettings); // FogCube → LightBuffer
            Camera fogCamera = renderingData.cameraData.camera;
            if(fogCamera != null && fogCamera.cameraType == CameraType.Game)
            {
                ActiveFogTex = lightBuffer.rt;
                ActiveFogCam = fogCamera;
            }
            cmd.SetGlobalInt(ForcedInvisibleId,1); // FogCube已经进入LightBuffer，禁止后续Transparent阶段重复输出

            //--------------------Camera Color--------------------
            RTHandle cameraColor = renderingData.cameraData.renderer.cameraColorTargetHandle;

            //--------------------Downsampled Depth--------------------
            if(usesDownscaling)
            {
                Blitter.BlitCameraTexture(cmd,cameraColor,downsampledDepth,compositeMaterial,downscaleDepthPassIndex); // Camera Depth → Low Resolution Depth
                cmd.SetGlobalTexture(DownsampledDepthId,downsampledDepth.nameID);
                cmd.SetGlobalFloat(DownscalingEdgeDepthThresholdId,manager.DownscalingEdgeDepthThreshold * 0.001f);
            }

            //--------------------Blur / Dither Settings--------------------
            compositeMaterial.SetTexture(BlueNoiseId,manager.BlueNoiseTexture);
            compositeMaterial.SetFloat(PostDitherStrengthId,manager.DitherStrength * 0.1f); // Manager Dither按缩放0.1
            compositeMaterial.SetFloat(BlurEdgeDepthThresholdId,manager.BlurEdgeDepthThreshold);

            bool usePostDither = manager.DitherStrength > 0f && manager.BlueNoiseTexture != null;

            CoreUtils.SetKeyword(compositeMaterial,"DITHER",usePostDither);
            CoreUtils.SetKeyword(compositeMaterial,"EDGE_PRESERVE",false);
            CoreUtils.SetKeyword(compositeMaterial,"EDGE_PRESERVE_UPSCALING",false);

            if(usesBlur && manager.BlurEdgePreserve)
            {
                bool useDownsampledDepth = usesDownscaling;
                CoreUtils.SetKeyword(compositeMaterial,"EDGE_PRESERVE",!useDownsampledDepth); // 全分辨率Fog直接使用Camera Depth
                CoreUtils.SetKeyword(compositeMaterial,"EDGE_PRESERVE_UPSCALING",useDownsampledDepth); // 低分辨率Fog使用Step22生成的低分辨率Depth
            }

            //--------------------Blur + Composite--------------------
            if(usesBlur)
            {
                cmd.SetGlobalFloat(BlurScaleId,manager.BlurSpread * manager.BlurDownscaling); // 第一次Blur补偿BlurRT自身降采样比例

                Blitter.BlitCameraTexture(cmd,lightBuffer,blurTexture,compositeMaterial,blurHorizontalPassIndex); // 第一次横向Blur

                cmd.SetGlobalFloat(BlurScaleId,manager.BlurSpread);

                for(int pass = 0;pass < manager.BlurPasses - 1;pass++)
                {
                    Blitter.BlitCameraTexture(cmd,blurTexture,blurTexture2,compositeMaterial,blurVerticalPassIndex); // 纵向Blur
                    Blitter.BlitCameraTexture(cmd,blurTexture2,blurTexture,compositeMaterial,blurHorizontalPassIndex); // 横向Blur，Ping-Pong回BlurTexture
                }

                if(usesDownscaling)
                {
                    Blitter.BlitCameraTexture(cmd,blurTexture,blurTexture2,compositeMaterial,blurVerticalFinalPassIndex); // 完成最后一次纵向Blur
                    Blitter.BlitCameraTexture(cmd,blurTexture2,cameraColor,compositeMaterial,depthAwareUpscalingPassIndex); // 深度感知上采样 → Camera Color
                }
                else
                {
                    Blitter.BlitCameraTexture(cmd,blurTexture,cameraColor,compositeMaterial,blurVerticalAndBlendPassIndex); // 最后纵向Blur + Manager Dither → Camera Color
                }
            }
            else if(usesDownscaling)
            {
                Blitter.BlitCameraTexture(cmd,lightBuffer,cameraColor,compositeMaterial,depthAwareUpscalingPassIndex); // 无Blur：低分辨率Fog直接深度感知上采样
            }
            else
            {
                Blitter.BlitCameraTexture(cmd,lightBuffer,cameraColor,compositeMaterial,compositePassIndex); // 无Blur无降采样：直接合成
            }

            context.ExecuteCommandBuffer(cmd);
            CommandBufferPool.Release(cmd);
        }
        
        public override void OnCameraCleanup(CommandBuffer cmd)
        {
            if(cmd == null) return;
            cmd.SetGlobalInt(ForcedInvisibleId,0); // 当前相机渲染结束后恢复，防止Preview Camera串改全局状态
            cmd.SetGlobalInt(UseTransparentDepthId,0);
        }
        
        private static int GetScaledSize(int sourceSize,float downscaling)
        {
            int scaledSize = Mathf.Max(1,Mathf.RoundToInt(sourceSize / Mathf.Max(downscaling,1f)));
            return Mathf.Max(2,scaledSize / 2 * 2); // 保持偶数尺寸
        }

        public void Dispose()
        {
            lightBuffer?.Release();
            lightBuffer = null;

            downsampledDepth?.Release();
            downsampledDepth = null;

            blurTexture?.Release();
            blurTexture = null;

            blurTexture2?.Release();
            blurTexture2 = null;
        }
    }

    public override void Create()
    {
        renderPass?.Dispose();
        renderPass = null;
        transparentDepthPass?.Dispose();
        transparentDepthPass = null;
        distantFogPass?.Dispose();
        distantFogPass = null;

        CoreUtils.Destroy(compositeMaterial);
        compositeMaterial = null;

        Shader fogShader = Shader.Find("GlobalVolumetricFog/GlobalVolumetricFog");

        if(fogShader == null)
        {
            Debug.LogError("没有找到 GlobalVolumetricFog Shader。");
            return;
        }

        compositeMaterial = CoreUtils.CreateEngineMaterial(fogShader);

        //--------------------Step 22--------------------
        int compositePassIndex = compositeMaterial.FindPass("LightBufferBlend");
        int downscaleDepthPassIndex = compositeMaterial.FindPass("DownscaleDepth");
        int depthAwareUpscalingPassIndex = compositeMaterial.FindPass("DepthAwareUpscalingBlend");

        //--------------------Step 23 Blur--------------------
        int blurHorizontalPassIndex = compositeMaterial.FindPass("BlurHorizontal");
        int blurVerticalPassIndex = compositeMaterial.FindPass("BlurVertical");
        int blurVerticalAndBlendPassIndex = compositeMaterial.FindPass("BlurVerticalAndBlend");
        int blurVerticalFinalPassIndex = compositeMaterial.FindPass("BlurVerticalFinal");

        if(compositePassIndex < 0 ||
           downscaleDepthPassIndex < 0 ||
           depthAwareUpscalingPassIndex < 0 ||
           blurHorizontalPassIndex < 0 ||
           blurVerticalPassIndex < 0 ||
           blurVerticalAndBlendPassIndex < 0 ||
           blurVerticalFinalPassIndex < 0)
        {
            Debug.LogError("GlobalVolumetricFog Shader 缺少 Renderer Feature 所需 Pass：LightBufferBlend、DownscaleDepth、DepthAwareUpscalingBlend、BlurHorizontal、BlurVertical、BlurVerticalAndBlend 或 BlurVerticalFinal。");

            CoreUtils.Destroy(compositeMaterial);
            compositeMaterial = null;
            return;
        }

        renderPass = new GlobalFogRenderPass(compositeMaterial,compositePassIndex,downscaleDepthPassIndex,depthAwareUpscalingPassIndex,blurHorizontalPassIndex,blurVerticalPassIndex,blurVerticalAndBlendPassIndex,blurVerticalFinalPassIndex);
    }

    public override void AddRenderPasses(ScriptableRenderer renderer,ref RenderingData renderingData)
    {
        GlobalFogManager manager = GlobalFogManager.Instance;

        Camera camera = renderingData.cameraData.camera;
        bool canRender = CanRender(manager,ref renderingData);
        bool hasNearFog = canRender && GlobalVolumetricFog.HasVisibleFog(camera,settings.fogLayerMask.value);
        if(!hasNearFog)
        {
            // 降采样切回1或遇到被过滤的编辑器相机时，清除上一帧留下的隐藏状态
            Shader.SetGlobalInt(ForcedInvisibleId,0);
            Shader.SetGlobalInt(UseTransparentDepthId,0);
            if(ActiveFogCam == camera) { ActiveFogTex = null; ActiveFogCam = null; }
        }
        if(!canRender || (!hasNearFog && !GlobalVolumetricFog.HasSubmittedDistantFog(camera))) return;

        int transparentMask = manager.IncludeTransparent.value & camera.cullingMask;
        if (transparentMask != 0)
        {
            if (transparentDepthPass == null) transparentDepthPass = new GlobalFogTransparentDepthPass();
            transparentDepthPass.Setup(transparentMask,settings.renderPassEvent);
            renderer.EnqueuePass(transparentDepthPass);
        }

        if (Application.isPlaying && camera.cameraType == CameraType.Game && camera.CompareTag("MainCamera") && !camera.stereoEnabled)
        {
            GlobalVolumetricFog fog = GlobalVolumetricFog.GetCacheableDistantFog(camera);
            if (fog != null)
            {
                if (distantFogPass == null) distantFogPass = new DistantFogCachePass(compositeMaterial.shader,compositeMaterial.FindPass("LightBufferBlend"));
                distantFogPass.Setup(fog);
                renderer.EnqueuePass(distantFogPass);
            }
        }

        if (hasNearFog)
        {
            renderPass.Setup(settings,manager);
            renderer.EnqueuePass(renderPass);
        }
    }

    private bool CanRender(GlobalFogManager manager,ref RenderingData renderingData)
    {
        if(manager == null || !manager.RequiresRendererFeature) return false;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        var debugSettings = UniversalRenderPipelineDebugDisplaySettings.Instance.renderingSettings;
        if(debugSettings.wireframeMode == DebugWireframeMode.None && debugSettings.overdrawMode != DebugOverdrawMode.None) return false;
#endif
        if(renderPass == null || compositeMaterial == null) return false;

        CameraData cameraData = renderingData.cameraData;
        Camera camera = cameraData.camera;

        if(camera == null) return false;
        if(cameraData.renderType == CameraRenderType.Overlay) return false;
        if(camera.cameraType == CameraType.Preview) return false;
        if(settings.ignoreReflectionCameras && camera.cameraType == CameraType.Reflection) return false;
        if((settings.cameraLayerMask.value & 1 << camera.gameObject.layer) == 0) return false;
        if((settings.fogLayerMask.value & camera.cullingMask) == 0) return false;
        if(camera.targetTexture != null && camera.targetTexture.format == RenderTextureFormat.Depth) return false;

        return true;
    }

    protected override void Dispose(bool disposing)
    {
        renderPass?.Dispose();
        renderPass = null;
        transparentDepthPass?.Dispose();
        transparentDepthPass = null;
        distantFogPass?.Dispose();
        distantFogPass = null;

        CoreUtils.Destroy(compositeMaterial);
        compositeMaterial = null;
        
        ActiveFogTex = null;
        ActiveFogCam = null;
        Shader.SetGlobalInt(ForcedInvisibleId,0);
    }
}
