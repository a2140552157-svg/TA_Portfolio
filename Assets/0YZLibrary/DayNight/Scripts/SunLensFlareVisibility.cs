using UnityEngine;
using UnityEngine.Rendering;

[DisallowMultipleComponent]
[RequireComponent(typeof(LensFlareComponentSRP))]
public class SunLensFlareVisibility : MonoBehaviour
{
    [Header("引用")]
    [SerializeField,InspectorName("昼夜控制器")] private DayNightController dayNightController;
    [SerializeField,InspectorName("白天耀斑组件")] private LensFlareComponentSRP lensFlare;
    [SerializeField,InspectorName("黄昏耀斑组件")] private LensFlareComponentSRP sunsetLensFlare;
    [SerializeField,InspectorName("全局体积雾")] private GlobalVolumetricFog globalFog;
    
    [Header("耀斑强度")]
    [SerializeField,Min(0f),InspectorName("白天耀斑强度")] private float baseIntensity = 0.2f;
    [SerializeField,Min(0f),InspectorName("黄昏耀斑强度")] private float sunsetBaseIntensity = 0.15f;

    [Header("白天与黄昏切换")]
    [SerializeField,Range(0f,1f),InspectorName("黄昏完全接管高度")] private float sunsetFullHeight = 0.08f;
    [SerializeField,Range(0f,1f),InspectorName("开始切换到黄昏高度")] private float sunsetFadeEndHeight = 0.3f;

    [Header("地平线淡出")]
    [SerializeField,Range(-0.2f,0.2f),InspectorName("完全消失高度")] private float horizonFadeStart = -0.02f;
    [SerializeField,Range(-0.2f,0.2f),InspectorName("完全显示高度")] private float horizonFadeEnd = 0.04f;

    [Header("云层遮挡")]
    [SerializeField,Range(0f,1f),InspectorName("开始遮挡云量")] private float cloudBlockStart = 0.08f;
    [SerializeField,Range(0f,1f),InspectorName("完全遮挡云量")] private float cloudBlockEnd = 0.6f;
    [SerializeField,Range(0,8),InspectorName("太阳周围采样半径")] private int sampleRadius = 2;
    [SerializeField,Range(1,10),InspectorName("采样间隔帧数")] private int sampleEveryFrames = 3;

    [Header("雾遮挡")]
    [SerializeField,InspectorName("叠加主雾遮挡")] private bool useMainFogSunOcclusion;

    [Header("过渡")]
    [SerializeField,Range(0.1f,30f),InspectorName("耀斑过渡速度")] private float transitionSpeed = 8f;

    [Header("当前状态")]
    [SerializeField,Range(0f,1f),InspectorName("当前白天权重")] private float currentDayWeight;
    [SerializeField,Range(0f,1f),InspectorName("当前黄昏权重")] private float currentSunsetWeight;
    [SerializeField,Range(0f,1f),InspectorName("当前云层可见度")] private float currentCloudVisibility = 1f;
    
    [Header("太阳圆盘雾衰减")]
    [SerializeField,Range(0f,2f),InspectorName("太阳圆盘额外雾衰减")] private float sunDiskFogResponse = 1f;
    private static readonly int FogSunVisibilityId = Shader.PropertyToID("_FogSunVisibility");
    private static readonly int FogSunResponseId = Shader.PropertyToID("_FogSunResponse");
    
    [SerializeField,Range(0f,1f),InspectorName("当前雾透射率")] private float currentFogVisibility = 1f;
    [SerializeField,Range(0f,1f),InspectorName("当前远景雾透射率")] private float currentDistantFogVisibility = 1f;
    
    
    private float targetDistantFogVisibility = 1f;
    private float targetCloudVisibility = 1f;
    private bool readbackPending;
    private int readbackFrame;
    private float targetFogVisibility = 1f;
    private bool fogReadbackPending;

    private void Reset()
    {
        LensFlareComponentSRP[] flares = GetComponents<LensFlareComponentSRP>();
        if(flares.Length > 0)
        {
            lensFlare = flares[0];
            baseIntensity = lensFlare.intensity;
        }
        if(flares.Length > 1) sunsetLensFlare = flares[1];
    }

    private void OnEnable()
    {
        if(lensFlare == null)
        {
            LensFlareComponentSRP[] flares = GetComponents<LensFlareComponentSRP>();
            if(flares.Length > 0) lensFlare = flares[0];
            if(flares.Length > 1 && sunsetLensFlare == null) sunsetLensFlare = flares[1];
        }

        if(globalFog == null)
            globalFog = FindObjectOfType<GlobalVolumetricFog>(true);
        
        targetDistantFogVisibility = 1f;//目标远景雾可见度
        currentDistantFogVisibility = 1f;//当前远景雾可见度
        
        targetCloudVisibility = 1f;
        currentCloudVisibility = 1f;
        readbackPending = false;
        readbackFrame = 0;
        targetFogVisibility = 1f;
        currentFogVisibility = 1f;
        fogReadbackPending = false;
        Shader.SetGlobalFloat(FogSunVisibilityId,1f);//在第一份真实雾数据回来以前，默认认为没有雾遮挡。
        Shader.SetGlobalFloat(FogSunResponseId,sunDiskFogResponse);
    }

    private void LateUpdate()
    {
        if(lensFlare == null) return;

        Vector3 sunDirection = dayNightController != null && dayNightController.state != null ? dayNightController.state.sunDirectionWS : -transform.forward;
        if(sunDirection.sqrMagnitude < 0.0001f)
        {
            lensFlare.intensity = 0f;
            if(sunsetLensFlare != null) sunsetLensFlare.intensity = 0f;
            return;
        }
        sunDirection.Normalize();

        //--------------------地平线权重--------------------
        float horizon01 = Mathf.InverseLerp(horizonFadeStart,horizonFadeEnd,sunDirection.y);
        float horizonWeight = Mathf.SmoothStep(0f,1f,horizon01);

        //--------------------白天与黄昏交叉渐变--------------------
        float sunset01 = Mathf.InverseLerp(sunsetFullHeight,sunsetFadeEndHeight,sunDirection.y);
        currentSunsetWeight = 1f - Mathf.SmoothStep(0f,1f,sunset01);
        currentDayWeight = 1f - currentSunsetWeight;

        //--------------------读取太阳位置的云量--------------------
        readbackFrame++;
        //太阳还在有效可见区域时，每隔 sampleEveryFrames 帧，同时去采一次“云遮挡”和“雾遮挡”
        if(horizonWeight > 0.001f && readbackFrame >= sampleEveryFrames)
        {
            readbackFrame = 0;
            RequestCloudVisibility(sunDirection);
            if(useMainFogSunOcclusion) RequestFogVisibility(sunDirection);
        }

        //--------------------最终强度--------------------
        float deltaTime = Time.unscaledDeltaTime;
        float blend = 1f - Mathf.Exp(-transitionSpeed * deltaTime);
        
        // 平滑逼近目标云层可见度，避免云遮挡变化导致耀斑强度瞬间跳变
        currentCloudVisibility = Mathf.Lerp(currentCloudVisibility,targetCloudVisibility,blend);
        
        //--------------------远景指数雾遮挡--------------------
        Camera fogCamera = GlobalFogRendererFeature.ActiveFogCam != null ? //优先使用体积雾系统当前正在渲染的相机
            GlobalFogRendererFeature.ActiveFogCam : Camera.main;

        targetDistantFogVisibility = globalFog != null
            ? globalFog.GetDistantFogSunVisibility(fogCamera,sunDirection) : 1f;

        currentDistantFogVisibility = Mathf.Lerp(currentDistantFogVisibility,targetDistantFogVisibility,blend);

        //--------------------可选主雾遮挡--------------------
        if(useMainFogSunOcclusion)
            currentFogVisibility = Mathf.Lerp(currentFogVisibility,targetFogVisibility,blend);
        else
        {
            currentFogVisibility = 1f;
            targetFogVisibility = 1f;
        }

        //远景指数雾永远作为基础遮挡；开启主雾后再把主雾透射率叠乘上去
        float totalFogVisibility = currentDistantFogVisibility * (useMainFogSunOcclusion ? currentFogVisibility : 1f);

        Shader.SetGlobalFloat(FogSunVisibilityId,totalFogVisibility);
        Shader.SetGlobalFloat(FogSunResponseId,sunDiskFogResponse);
        // 合并地平线、云层和雾对太阳的总可见度
        float environmentVisibility = horizonWeight * currentCloudVisibility * totalFogVisibility;
        // 计算白天耀斑目标强度
        float dayTargetIntensity = baseIntensity * currentDayWeight * environmentVisibility;
        // 计算黄昏耀斑目标强度
        float sunsetTargetIntensity = sunsetBaseIntensity * currentSunsetWeight * environmentVisibility;
    
        lensFlare.intensity = Mathf.Lerp(lensFlare.intensity,dayTargetIntensity,blend);
        if(sunsetLensFlare != null) sunsetLensFlare.intensity = Mathf.Lerp(sunsetLensFlare.intensity,
            sunsetTargetIntensity,blend);
    }
        
    private void RequestFogVisibility(Vector3 sunDirection)
{
    // 上一次雾纹理异步读取还没结束时，不重复发起新的读取请求
    if(fogReadbackPending) return;

    // 当前平台不支持 AsyncGPUReadback 时直接认为雾完全可见
    if(!SystemInfo.supportsAsyncGPUReadback)
    {
        targetFogVisibility = 1f;
        Debug.LogAssertion("当前系统不支持异步回读,已将目标雾的可见性设置为1");
        return;
    }

    // 获取当前 Game Camera 对应的体积雾 LightBuffer 和相机
    RenderTexture fogTexture = GlobalFogRendererFeature.ActiveFogTex;// 当前体积雾 LightBuffer
    Camera fogCamera = GlobalFogRendererFeature.ActiveFogCam;//生成这张lightbuffer的Game Cam

    // 雾纹理或相机无效时，不进行读取
    if(fogTexture == null || fogCamera == null || !fogTexture.IsCreated())
    {
        targetFogVisibility = 1f;
        return;
    }

    // 沿太阳方向构造一个远处世界坐标点，再转换成太阳在屏幕中的 Viewport 坐标
    //worldtoViewPoint : 把一个世界空间中的3d点,转换成它出现在相机画面的什么位置
    Vector3 viewport = fogCamera.WorldToViewportPoint(fogCamera.transform.position + sunDirection * 10000f);

    // 太阳位于相机后方或屏幕范围之外时，不需要采样雾
    if(viewport.z <= 0f || viewport.x < 0f || viewport.x > 1f || viewport.y < 0f || viewport.y > 1f)
    {
        targetFogVisibility = 1f;
        return;
    }

    // 把太阳的 Viewport 坐标转换成 Fog LightBuffer 中的像素坐标
    int centerX = Mathf.RoundToInt(viewport.x * (fogTexture.width - 1));
    int centerY = Mathf.RoundToInt(viewport.y * (fogTexture.height - 1));

    // 根据 sampleRadius 计算太阳周围需要读取的像素区域
    int radius = Mathf.Max(0,sampleRadius);
    int xMin = Mathf.Clamp(centerX - radius,0,fogTexture.width - 1);
    int xMax = Mathf.Clamp(centerX + radius,0,fogTexture.width - 1);
    int yMin = Mathf.Clamp(centerY - radius,0,fogTexture.height - 1);
    int yMax = Mathf.Clamp(centerY + radius,0,fogTexture.height - 1);

    // 标记当前已有雾读取请求正在进行
    fogReadbackPending = true;

    // 异步读取太阳附近的 Fog LightBuffer 像素，完成后进入 OnFogReadback
    AsyncGPUReadback.Request(
        fogTexture,                 // 从 Fog LightBuffer 读取
        0,                          // 读取 Mip 0
        xMin,                       // 读取区域 X 起点
        xMax - xMin + 1,            // 读取区域宽度
        yMin,                       // 读取区域 Y 起点
        yMax - yMin + 1,            // 读取区域高度
        0,                          // 2D纹理从 Z=0 开始
        1,                          // 只读取一层
        TextureFormat.RGBAFloat,    // 以 RGBA Float 格式返回像素
        OnFogReadback               // GPU读取完成后调用这个函数
    );
}

private void OnFogReadback(AsyncGPUReadbackRequest request)
{
    // 当前异步读取已经完成，允许下一次重新发起请求
    fogReadbackPending = false;

    //主雾遮挡已经关闭时，丢弃还没返回的旧 Readback 结果
    if(!useMainFogSunOcclusion) return;

    // GPU Readback 出错时保留上一帧结果
    if(!isActiveAndEnabled || request.hasError) return;

    // 取得刚才读取到的太阳附近 Fog LightBuffer 像素
    var pixels = request.GetData<Color>();
    if(pixels.Length == 0) return;

    // 统计太阳附近所有像素的平均 Fog Alpha，得到这一方向的平均雾不透明度
    float fogOpacity = 0f;
    for(int index = 0;index < pixels.Length;index++) 
        fogOpacity += Mathf.Clamp01(pixels[index].a);
    fogOpacity /= pixels.Length;

    // Fog Alpha 是不透明度，因此 1-Alpha 才是太阳光能够穿过雾的比例
    targetFogVisibility = 1f - fogOpacity;
}

    private void RequestCloudVisibility(Vector3 sunDirection)
    {
        if(readbackPending) return;
        if(!SystemInfo.supportsAsyncGPUReadback)
        {
            targetCloudVisibility = 1f;
            return;
        }

        RenderTexture cloudTexture = CloudExerRendererFeatureV3.ActiveCloudTexture;
        Camera cloudCamera = CloudExerRendererFeatureV3.ActiveCloudCamera;
        if(cloudTexture == null || cloudCamera == null || cloudCamera.cameraType != CameraType.Game || !cloudTexture.IsCreated())
        {
            targetCloudVisibility = 1f;
            return;
        }

        Vector3 viewport = cloudCamera.WorldToViewportPoint(cloudCamera.transform.position + sunDirection * 10000f);
        if(viewport.z <= 0f || viewport.x < 0f || viewport.x > 1f || viewport.y < 0f || viewport.y > 1f)
        {
            targetCloudVisibility = 1f;
            return;
        }

        int centerX = Mathf.RoundToInt(viewport.x * (cloudTexture.width - 1));
        int centerY = Mathf.RoundToInt(viewport.y * (cloudTexture.height - 1));
        int radius = Mathf.Max(0,sampleRadius);
        int xMin = Mathf.Clamp(centerX - radius,0,cloudTexture.width - 1);
        int xMax = Mathf.Clamp(centerX + radius,0,cloudTexture.width - 1);
        int yMin = Mathf.Clamp(centerY - radius,0,cloudTexture.height - 1);
        int yMax = Mathf.Clamp(centerY + radius,0,cloudTexture.height - 1);

        readbackPending = true;
        AsyncGPUReadback.Request(cloudTexture,0,xMin,xMax - xMin + 1,yMin,
            yMax - yMin + 1,0,1,TextureFormat.RGBAFloat,OnCloudReadback);
    }

    private void OnCloudReadback(AsyncGPUReadbackRequest request)
    {
        readbackPending = false;
        if(!isActiveAndEnabled || request.hasError) return;

        var pixels = request.GetData<Color>();
        if(pixels.Length == 0) return;

        float cloudOpacity = 0f;
        for(int index = 0;index < pixels.Length;index++) cloudOpacity += Mathf.Clamp01(pixels[index].a);
        cloudOpacity /= pixels.Length;

        float cloudBlock01 = Mathf.InverseLerp(cloudBlockStart,cloudBlockEnd,cloudOpacity);
        float cloudBlockWeight = Mathf.SmoothStep(0f,1f,cloudBlock01);
        targetCloudVisibility = 1f - cloudBlockWeight;
    }

    private void OnDisable()
    {
        if(lensFlare != null) lensFlare.intensity = 0f;
        if(sunsetLensFlare != null) sunsetLensFlare.intensity = 0f;
        Shader.SetGlobalFloat(FogSunVisibilityId,1f);
    }

    private void OnValidate()
    {
        horizonFadeEnd = Mathf.Max(horizonFadeEnd,horizonFadeStart + 0.001f);
        sunsetFadeEndHeight = Mathf.Max(sunsetFadeEndHeight,sunsetFullHeight + 0.001f);
        cloudBlockEnd = Mathf.Max(cloudBlockEnd,cloudBlockStart + 0.001f);
        sampleEveryFrames = Mathf.Max(1,sampleEveryFrames);
    }
}
