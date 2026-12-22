using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;
using Layer = BurstSequenceController.Stage4BoomCrownLayer;

internal sealed class Stage4BoomCrown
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

    const int SegmentsU = 96, SegmentsV = 24;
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
    static readonly int BurstTimeId = Shader.PropertyToID("_BurstTime");
    static readonly int BoomProgressId = Shader.PropertyToID("_BoomProgress");
    static readonly int BoomEnvId = Shader.PropertyToID("_BoomEnv");
    static readonly int StartExpandId = Shader.PropertyToID("_StartExpand");
    static readonly int EndExpandId = Shader.PropertyToID("_EndExpand");
    static readonly int BottomExpandMulId = Shader.PropertyToID("_BottomExpandMul");
    static readonly int ExpandPowerId = Shader.PropertyToID("_ExpandPower");
    static readonly int InnerLagId = Shader.PropertyToID("_InnerLag");
    static readonly int MinRingWidthId = Shader.PropertyToID("_MinRingWidth");
    static readonly int NearCameraFadeId = Shader.PropertyToID("_NearCameraFade");
    static readonly int StartHeightScaleId = Shader.PropertyToID("_StartHeightScale");
    static readonly int EndHeightScaleId = Shader.PropertyToID("_EndHeightScale");
    static readonly int LatTravelId = Shader.PropertyToID("_LatTravel");
    static readonly int BottomRadiusId = Shader.PropertyToID("_BottomRadius");
    static readonly int TopRadiusId = Shader.PropertyToID("_TopRadius");
    static readonly int HeightId = Shader.PropertyToID("_Height");
    static readonly int ArcAngleDegId = Shader.PropertyToID("_ArcAngleDeg");
    static readonly int DepthScaleId = Shader.PropertyToID("_DepthScale");
    static readonly int FlarePowerId = Shader.PropertyToID("_FlarePower");
    static readonly int HeightPowerId = Shader.PropertyToID("_HeightPower");
    static readonly int RadiusJitterId = Shader.PropertyToID("_RadiusJitter");
    static readonly int LatMinId = Shader.PropertyToID("_LatMin");
    static readonly int LatMaxId = Shader.PropertyToID("_LatMax");
    static readonly int LatMinSoftId = Shader.PropertyToID("_LatMinSoft");
    static readonly int LatMaxSoftId = Shader.PropertyToID("_LatMaxSoft");
    static readonly int EdgeNoiseAmpId = Shader.PropertyToID("_EdgeNoiseAmp");
    static readonly int RadialRepeatUId = Shader.PropertyToID("_RadialRepeatU");
    static readonly int WindTilePerSpikeId = Shader.PropertyToID("_WindTilePerSpike");
    static readonly int RepeatVId = Shader.PropertyToID("_RepeatV");
    static readonly int BurstSpeedId = Shader.PropertyToID("_BurstSpeed");
    static readonly int NoiseLodId = Shader.PropertyToID("_NoiseLod");
    static readonly int DistortStrengthId = Shader.PropertyToID("_DistortStrength");
    static readonly int SpikeShapeId = Shader.PropertyToID("_SpikeShape");
    static readonly int SpikeWidthId = Shader.PropertyToID("_SpikeWidth");
    static readonly int SpikeJitterId = Shader.PropertyToID("_SpikeJitter");
    static readonly int WideStrengthId = Shader.PropertyToID("_WideStrength");
    static readonly int CloudStrengthId = Shader.PropertyToID("_CloudStrength");
    static readonly int DetailStrengthId = Shader.PropertyToID("_DetailStrength");
    static readonly int FineStrengthId = Shader.PropertyToID("_FineStrength");
    static readonly int RootCoreStrengthId = Shader.PropertyToID("_RootCoreStrength");
    static readonly int CutThresholdId = Shader.PropertyToID("_CutThreshold");
    static readonly int SoftDepthFadeId = Shader.PropertyToID("_SoftDepthFade");
    static readonly int CoreColorId = Shader.PropertyToID("_CoreColor");
    static readonly int MidColorId = Shader.PropertyToID("_MidColor");
    static readonly int EdgeColorId = Shader.PropertyToID("_EdgeColor");
    static readonly int AdditiveGlowId = Shader.PropertyToID("_AdditiveGlow");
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
        var result = new Mesh { name = "Stage4_BoomCrown", hideFlags = HideFlags.HideAndDontSave };
        result.vertices = vertices;
        result.SetUVs(0, uv);
        result.SetTriangles(indices, 0, false);
        result.bounds = new Bounds(Vector3.zero, Vector3.one * 2400f);
        result.UploadMeshData(true);
        return result;
    }

    bool EnsureMesh(MonoBehaviour host)
    {
        if (!go || !renderer || !material || !mesh)
        {
            Dispose();
            var shader = Resources.Load<Shader>("Stage4BoomCrown");
            if (!shader) shader = Shader.Find("0YZLibrary/Stage4BoomCrown");
            if (!shader || !shader.isSupported) return false;
            go = new GameObject("Stage4_BoomCrown") { hideFlags = HideFlags.HideAndDontSave, layer = host.gameObject.layer };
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

    public void Update(MonoBehaviour host, Vector3 anchorPos, Vector3 horizFwd, float burstTime, float boomProgress, float boomEnv, in Config cfg)
    {
        var layer = cfg.layer;
        if (layer == null || layer.opacity <= 0.0001f || boomEnv <= 0f)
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
        Vector3 horizRight = Vector3.Cross(Vector3.up, horizFwd).normalized;
        float waveP = 1f - Mathf.Pow(1f - Mathf.Clamp01(boomProgress), Mathf.Max(0.25f, layer.expandPower));
        Vector3 origin = anchorPos + horizRight * layer.originOffset.x + Vector3.up * layer.originOffset.y + horizFwd * (layer.originOffset.z - layer.rushTowardCam * waveP);
        Quaternion rot = Quaternion.LookRotation(horizFwd, Vector3.up) * Quaternion.Euler(layer.pitchDeg, layer.yawOffsetDeg, 0f);
        go.transform.SetPositionAndRotation(origin, rot);
        properties.SetTexture(WindTexId, wind);
        properties.SetTexture(NoiseTexId, noise);
        properties.SetFloat(BurstTimeId, burstTime);
        properties.SetFloat(BoomProgressId, boomProgress);
        properties.SetFloat(BoomEnvId, boomEnv);
        properties.SetFloat(StartExpandId, layer.startExpand);
        properties.SetFloat(EndExpandId, layer.endExpand);
        properties.SetFloat(BottomExpandMulId, layer.bottomExpandMul);
        properties.SetFloat(ExpandPowerId, layer.expandPower);
        properties.SetFloat(InnerLagId, layer.innerLag);
        properties.SetFloat(MinRingWidthId, layer.minRingWidth);
        properties.SetFloat(NearCameraFadeId, layer.nearCameraFade);
        properties.SetFloat(StartHeightScaleId, layer.startHeightScale);
        properties.SetFloat(EndHeightScaleId, layer.endHeightScale);
        properties.SetFloat(LatTravelId, layer.latTravel);
        properties.SetFloat(BottomRadiusId, layer.bottomRadius);
        properties.SetFloat(TopRadiusId, layer.topRadius);
        properties.SetFloat(HeightId, layer.height);
        properties.SetFloat(ArcAngleDegId, layer.arcAngleDeg);
        properties.SetFloat(DepthScaleId, layer.depthScale);
        properties.SetFloat(FlarePowerId, layer.flarePower);
        properties.SetFloat(HeightPowerId, layer.heightPower);
        properties.SetFloat(RadiusJitterId, layer.radiusJitter);
        properties.SetFloat(LatMinId, layer.latMin);
        properties.SetFloat(LatMaxId, layer.latMax);
        properties.SetFloat(LatMinSoftId, layer.latMinSoft);
        properties.SetFloat(LatMaxSoftId, layer.latMaxSoft);
        properties.SetFloat(EdgeNoiseAmpId, layer.edgeNoiseAmp);
        properties.SetFloat(RadialRepeatUId, layer.radialRepeatU);
        properties.SetFloat(WindTilePerSpikeId, layer.windTilePerSpike);
        properties.SetFloat(RepeatVId, layer.repeatV);
        properties.SetFloat(BurstSpeedId, layer.burstSpeed);
        properties.SetFloat(NoiseLodId, layer.noiseLod);
        properties.SetFloat(DistortStrengthId, layer.distortStrength);
        properties.SetFloat(SpikeShapeId, layer.spikeShape);
        properties.SetFloat(SpikeWidthId, layer.spikeWidth);
        properties.SetFloat(SpikeJitterId, layer.spikeJitter);
        properties.SetFloat(WideStrengthId, layer.wideStrength);
        properties.SetFloat(CloudStrengthId, layer.cloudStrength);
        properties.SetFloat(DetailStrengthId, layer.detailStrength);
        properties.SetFloat(FineStrengthId, layer.fineStrength);
        properties.SetFloat(RootCoreStrengthId, layer.rootCoreStrength);
        properties.SetFloat(CutThresholdId, layer.cutThreshold);
        properties.SetFloat(SoftDepthFadeId, layer.softDepthFade);
        properties.SetColor(CoreColorId, layer.coreColor);
        properties.SetColor(MidColorId, layer.midColor);
        properties.SetColor(EdgeColorId, layer.edgeColor);
        properties.SetFloat(AdditiveGlowId, layer.additiveGlow);
        properties.SetFloat(MaxBrightnessId, layer.maxBrightness);
        properties.SetFloat(OpacityId, layer.opacity);
        if (!renderer.enabled) renderer.enabled = true;
    }

    public void SetBurstTime(float time) { if (material) properties.SetFloat(BurstTimeId, time); }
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
