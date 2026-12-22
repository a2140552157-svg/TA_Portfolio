using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;
using Layer = BurstSequenceController.Stage4RetreatAirflowLayer;

internal sealed class Stage4RetreatAirflow
{
    internal readonly struct Config
    {
        public readonly Layer layer;
        public readonly Texture2D fallbackWindTexture, fallbackNoiseTexture;
        public Config(Layer settings, Texture2D wind, Texture2D noise)
        {
            layer = settings;
            fallbackWindTexture = wind;
            fallbackNoiseTexture = noise;
        }
    }

    const int SegmentsU = 32, SegmentsV = 24;
    readonly Stage3MaterialState properties = new Stage3MaterialState();
    GameObject go;
    MeshRenderer renderer;
    Mesh mesh;
    Material material;
#if UNITY_EDITOR
    Texture2D windFallback, noiseFallback;
#endif
    static readonly int WindTexId = Shader.PropertyToID("_WindTex");
    static readonly int NoiseTexId = Shader.PropertyToID("_NoiseTex");
    static readonly int FrustumScaleId = Shader.PropertyToID("_FrustumScale");
    static readonly int RawProgressId = Shader.PropertyToID("_RawProgress");
    static readonly int RetreatProgressId = Shader.PropertyToID("_RetreatProgress");
    static readonly int FlowTimeId = Shader.PropertyToID("_FlowTime");
    static readonly int CoreColorId = Shader.PropertyToID("_CoreColor");
    static readonly int MidColorId = Shader.PropertyToID("_MidColor");
    static readonly int SurgeHoldId = Shader.PropertyToID("_SurgeHold");
    static readonly int SurgeFillId = Shader.PropertyToID("_SurgeFill");
    static readonly int AdditiveGlowId = Shader.PropertyToID("_AdditiveGlow");
    static readonly int WingColorId = Shader.PropertyToID("_WingColor");
    static readonly int TileUId = Shader.PropertyToID("_TileU");
    static readonly int TileVId = Shader.PropertyToID("_TileV");
    static readonly int FlowSpeedId = Shader.PropertyToID("_FlowSpeed");
    static readonly int SoftnessLodId = Shader.PropertyToID("_SoftnessLod");
    static readonly int CrossSpreadId = Shader.PropertyToID("_CrossSpread");
    static readonly int BottomFlareId = Shader.PropertyToID("_BottomFlare");
    static readonly int SheetWidthId = Shader.PropertyToID("_SheetWidth");
    static readonly int StartDepthId = Shader.PropertyToID("_StartDepth");
    static readonly int PushBackDepthId = Shader.PropertyToID("_PushBackDepth");
    static readonly int WingNearBiasId = Shader.PropertyToID("_WingNearBias");
    static readonly int StartOffsetYId = Shader.PropertyToID("_StartOffsetY");
    static readonly int EndOffsetYId = Shader.PropertyToID("_EndOffsetY");
    static readonly int RetreatSpreadXId = Shader.PropertyToID("_RetreatSpreadX");
    static readonly int CenterLeadId = Shader.PropertyToID("_CenterLead");
    static readonly int EdgeNoiseAmpId = Shader.PropertyToID("_EdgeNoiseAmp");
    static readonly int RetreatSoftnessId = Shader.PropertyToID("_RetreatSoftness");
    static readonly int LateCenterOpenId = Shader.PropertyToID("_LateCenterOpen");
    static readonly int FadeInRatioId = Shader.PropertyToID("_FadeInRatio");
    static readonly int FadeOutStartId = Shader.PropertyToID("_FadeOutStart");
    static readonly int WideStrengthId = Shader.PropertyToID("_WideStrength");
    static readonly int CloudStrengthId = Shader.PropertyToID("_CloudStrength");
    static readonly int DetailStrengthId = Shader.PropertyToID("_DetailStrength");
    static readonly int FineStrengthId = Shader.PropertyToID("_FineStrength");
    static readonly int MistStrengthId = Shader.PropertyToID("_MistStrength");
    static readonly int CutThresholdId = Shader.PropertyToID("_CutThreshold");
    static readonly int DistortStrengthId = Shader.PropertyToID("_DistortStrength");
    static readonly int CrestGlowId = Shader.PropertyToID("_CrestGlow");
    static readonly int MaxBrightnessId = Shader.PropertyToID("_MaxBrightness");
    static readonly int OpacityId = Shader.PropertyToID("_Opacity");

    public bool IsVisible => renderer && renderer.enabled && material;

    static Mesh BuildMesh()
    {
        const int stride = SegmentsU + 1, count = 2 * stride * (SegmentsV + 1);
        var vertices = new Vector3[count];
        var uv = new List<Vector4>(count);
        var indices = new int[2 * SegmentsU * SegmentsV * 6];
        int cursor = 0;
        for (int layer = 1; layer >= 0; layer--)
        for (int y = 0; y <= SegmentsV; y++)
        for (int x = 0; x <= SegmentsU; x++)
        {
            int i = uv.Count;
            float u = (float)x / SegmentsU, v = (float)y / SegmentsV;
            vertices[i] = new Vector3(u, v, layer);
            uv.Add(new Vector4(u, v, layer, 0f));
            if (x == SegmentsU || y == SegmentsV) continue;
            indices[cursor++] = i;
            indices[cursor++] = i + stride;
            indices[cursor++] = i + 1;
            indices[cursor++] = i + 1;
            indices[cursor++] = i + stride;
            indices[cursor++] = i + stride + 1;
        }
        var result = new Mesh { name = "Stage4_RetreatAirflow", hideFlags = HideFlags.HideAndDontSave };
        result.vertices = vertices;
        result.SetUVs(0, uv);
        result.SetTriangles(indices, 0, false);
        result.bounds = new Bounds(new Vector3(0f, 0f, 30f), Vector3.one * 300f);
        result.UploadMeshData(true);
        return result;
    }

    bool EnsureMesh(MonoBehaviour host)
    {
        if (!go || !renderer || !material || !mesh)
        {
            Dispose();
            var shader = Resources.Load<Shader>("Stage4RetreatAirflow");
            if (!shader) shader = Shader.Find("0YZLibrary/Stage4RetreatAirflow");
            if (!shader || !shader.isSupported) return false;
            go = new GameObject("Stage4_RetreatAirflow") { hideFlags = HideFlags.HideAndDontSave, layer = host.gameObject.layer };
            mesh = BuildMesh();
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            material = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            properties.Bind(material);
            renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            renderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
        }
        var scene = host.gameObject.scene;
        if (scene.isLoaded && go.scene != scene) SceneManager.MoveGameObjectToScene(go, scene);
        return true;
    }

    public void Update(MonoBehaviour host, Camera cam, float rawProgress, float easedProgress, float flowTime, in Config cfg)
    {
        var layer = cfg.layer;
        if (!cam || layer == null || layer.opacity <= 0.0001f || rawProgress <= 0f || rawProgress >= 1f)
        {
            Hide();
            return;
        }
        Texture2D wind = layer.windTextureOverride ? layer.windTextureOverride : cfg.fallbackWindTexture;
        Texture2D noise = layer.noiseTextureOverride ? layer.noiseTextureOverride : cfg.fallbackNoiseTexture;
#if UNITY_EDITOR
        if (!wind)
        {
            if (!windFallback) windFallback = UnityEditor.AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/0YZLibrary/Textures/wind/T_WindBands_RGB.png");
            wind = windFallback;
        }
        if (!noise)
        {
            if (!noiseFallback) noiseFallback = UnityEditor.AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/0YZLibrary/Textures/wind/T_WindNoise_RGB.png");
            noise = noiseFallback;
        }
#endif
        if (!wind || !noise || !EnsureMesh(host))
        {
            Hide();
            return;
        }
        var pose = cam.transform;
        go.transform.SetPositionAndRotation(pose.TransformPoint(layer.originOffset), pose.rotation * Quaternion.Euler(layer.pitchOffsetDeg, 0f, 0f));
        float tanHalfFov = Mathf.Tan(Mathf.Clamp(cam.fieldOfView, 10f, 150f) * 0.5f * Mathf.Deg2Rad);
        float halfHeight = tanHalfFov * layer.startDepth;
        properties.SetVector(FrustumScaleId, new Vector4(halfHeight * cam.aspect, halfHeight, 0f, 0f));
        properties.SetTexture(WindTexId, wind);
        properties.SetTexture(NoiseTexId, noise);
        properties.SetFloat(RawProgressId, rawProgress);
        properties.SetFloat(RetreatProgressId, easedProgress);
        SetFlowTime(flowTime);
        properties.SetFloat(TileUId, layer.tileU);
        properties.SetFloat(TileVId, layer.tileV);
        properties.SetFloat(FlowSpeedId, layer.flowSpeed);
        properties.SetFloat(SoftnessLodId, layer.softnessLod);
        properties.SetFloat(CrossSpreadId, layer.crossSpread);
        properties.SetFloat(BottomFlareId, layer.bottomFlare);
        properties.SetFloat(SheetWidthId, layer.sheetWidth);
        properties.SetFloat(StartDepthId, layer.startDepth);
        properties.SetFloat(PushBackDepthId, layer.pushBackDepth);
        properties.SetFloat(WingNearBiasId, layer.wingNearBias);
        properties.SetFloat(StartOffsetYId, layer.startOffsetY);
        properties.SetFloat(EndOffsetYId, layer.endOffsetY);
        properties.SetFloat(RetreatSpreadXId, layer.retreatSpreadX);
        properties.SetFloat(CenterLeadId, layer.centerLead);
        properties.SetFloat(EdgeNoiseAmpId, layer.edgeNoiseAmp);
        properties.SetFloat(RetreatSoftnessId, layer.retreatSoftness);
        properties.SetFloat(LateCenterOpenId, layer.lateCenterOpen);
        properties.SetFloat(FadeInRatioId, layer.fadeInRatio);
        properties.SetFloat(FadeOutStartId, layer.fadeOutStart);
        properties.SetFloat(WideStrengthId, layer.wideStrength);
        properties.SetFloat(CloudStrengthId, layer.cloudStrength);
        properties.SetFloat(DetailStrengthId, layer.detailStrength);
        properties.SetFloat(FineStrengthId, layer.fineStrength);
        properties.SetFloat(MistStrengthId, layer.mistStrength);
        properties.SetFloat(CutThresholdId, layer.cutThreshold);
        properties.SetFloat(DistortStrengthId, layer.distortStrength);
        properties.SetFloat(CrestGlowId, layer.crestGlow);
        properties.SetFloat(MaxBrightnessId, layer.maxBrightness);
        properties.SetFloat(OpacityId, layer.opacity);
        properties.SetColor(CoreColorId, layer.coreColor);
        properties.SetColor(MidColorId, layer.midColor);
        properties.SetFloat(SurgeHoldId, layer.surgeHold);
        properties.SetFloat(SurgeFillId, layer.surgeFill);
        properties.SetFloat(AdditiveGlowId, layer.additiveGlow);
        properties.SetColor(WingColorId, layer.wingColor);
        if (!renderer.enabled) renderer.enabled = true;
    }

    public void SetFlowTime(float time) { if (material) properties.SetFloat(FlowTimeId, time); }
    public void Hide() { if (renderer && renderer.enabled) renderer.enabled = false; }

    static void Release(Object obj)
    {
        if (!obj) return;
        if (Application.isPlaying) Object.Destroy(obj);
        else Object.DestroyImmediate(obj);
    }

    public void Dispose()
    {
        Hide();
        Release(go);
        Release(mesh);
        Release(material);
        properties.Bind(null);
        go = null;
        renderer = null;
        mesh = null;
        material = null;
    }
}
