using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

internal sealed class Stage3RadialWind
{
    internal struct Config
    {
        public Texture2D texture, noiseTexture;
        public Vector3 originOffset;
        public float bottomRadius, topRadius, height, arcAngleDeg;
        public float innerJitter, centerDepth;
        public float depthScale, flattenAmount, speed, wideTileU;
        public float fineTileU, wideStrength, fineStrength, mistStrength;
        public float cloudStrength, detailStrength;
        public float cutThreshold, opacity;
        public Color nearColor, farColor;
    }

    const int SegmentsU = 64, SegmentsV = 20;
    static readonly int WindTexId = Shader.PropertyToID("_WindTex");
    static readonly int NoiseTexId = Shader.PropertyToID("_NoiseTex");
    static readonly int WindTimeId = Shader.PropertyToID("_WindTime");
    static readonly int ProgressId = Shader.PropertyToID("_Progress");
    static readonly int BottomRadiusId = Shader.PropertyToID("_BottomRadius");
    static readonly int InnerJitterId = Shader.PropertyToID("_InnerJitter");
    static readonly int CenterDepthId = Shader.PropertyToID("_CenterDepth");
    static readonly int TopRadiusId = Shader.PropertyToID("_TopRadius");
    static readonly int HeightId = Shader.PropertyToID("_Height");
    static readonly int ArcAngleDegId = Shader.PropertyToID("_ArcAngleDeg");
    static readonly int DepthScaleId = Shader.PropertyToID("_DepthScale");
    static readonly int FlattenAmountId = Shader.PropertyToID("_FlattenAmount");
    static readonly int SpeedId = Shader.PropertyToID("_Speed");
    static readonly int WideTileUId = Shader.PropertyToID("_WideTileU");
    static readonly int FineTileUId = Shader.PropertyToID("_FineTileU");
    static readonly int WideStrengthId = Shader.PropertyToID("_WideStrength");
    static readonly int CloudStrengthId = Shader.PropertyToID("_CloudStrength");
    static readonly int DetailStrengthId = Shader.PropertyToID("_DetailStrength");
    static readonly int FineStrengthId = Shader.PropertyToID("_FineStrength");
    static readonly int MistStrengthId = Shader.PropertyToID("_MistStrength");
    static readonly int CutThresholdId = Shader.PropertyToID("_CutThreshold");
    static readonly int NearColorId = Shader.PropertyToID("_NearColor");
    static readonly int FarColorId = Shader.PropertyToID("_FarColor");
    static readonly int OpacityId = Shader.PropertyToID("_Opacity");
    GameObject go;
    MeshRenderer renderer;
    Mesh mesh;
    Material material;
#if UNITY_EDITOR
    Texture2D fallback, noiseFallback;
#endif

    //--------------------静态参数网格，远壳先绘制--------------------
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
            vertices[i] = new Vector3(u - 0.5f, v, layer);
            uv.Add(new Vector4(u, v, layer, 0f));
            if (x == SegmentsU || y == SegmentsV) continue;
            indices[cursor++] = i;
            indices[cursor++] = i + stride;
            indices[cursor++] = i + 1;
            indices[cursor++] = i + 1;
            indices[cursor++] = i + stride;
            indices[cursor++] = i + stride + 1;
        }
        var result = new Mesh { name = "Stage3_RadialWind", hideFlags = HideFlags.HideAndDontSave };
        result.vertices = vertices;
        result.SetUVs(0, uv);
        result.SetTriangles(indices, 0, false);
        result.bounds = new Bounds(Vector3.zero, Vector3.one * 460f); // 最大外扩及纵深约 226
        result.UploadMeshData(true);
        return result;
    }

    bool EnsureMesh(MonoBehaviour host)
    {
        if (!go || !renderer || !material || !mesh)
        {
            Dispose();
            Shader shader = Resources.Load<Shader>("Stage3RadialWind");
            if (!shader) shader = Shader.Find("0YZLibrary/Stage3RadialWind");
            if (!shader) return false;
            go = new GameObject("Stage3_RadialWind") { hideFlags = HideFlags.HideAndDontSave, layer = host.gameObject.layer };
            mesh = BuildMesh();
            material = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            renderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
        }
        Scene scene = host.gameObject.scene;
        if (go.scene != scene && scene.isLoaded) SceneManager.MoveGameObjectToScene(go, scene);
        return true;
    }

    public bool IsVisible => renderer && renderer.enabled && material;

    public void SetWindTime(float windTime)
    {
        if (material) material.SetFloat(WindTimeId, windTime);
    }

    public void Hide()
    {
        if (renderer && renderer.enabled) renderer.enabled = false;
    }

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
        go = null;
        renderer = null;
        mesh = null;
        material = null;
    }

    //--------------------第三镜局部时间与相机水平基底--------------------
    public void Update(MonoBehaviour host, Camera cam, float localTime, float progress, in Config cfg)
    {
        Texture2D texture = cfg.texture, noiseTexture = cfg.noiseTexture;
#if UNITY_EDITOR
        if (!texture)
        {
            if (!fallback) fallback = UnityEditor.AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/0YZLibrary/Textures/Alpha/T_WindBands_RGB.png");
            if (!fallback) fallback = UnityEditor.AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/0YZLibrary/Textures/wind/T_WindBands_RGB.png");
            texture = fallback;
        }
        if (!noiseTexture)
        {
            if (!noiseFallback) noiseFallback = UnityEditor.AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/0YZLibrary/Textures/Noise/T_WindNoise_RGB.png");
            if (!noiseFallback) noiseFallback = UnityEditor.AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/0YZLibrary/Textures/wind/T_WindNoise_RGB.png");
            noiseTexture = noiseFallback;
        }
#endif
        if (!cam || !texture || !noiseTexture || !EnsureMesh(host))
        {
            Hide();
            return;
        }
        Vector3 horizFwd = Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up).normalized;
        if (horizFwd.sqrMagnitude < 1e-6f) horizFwd = Vector3.forward;
        Vector3 horizRight = Vector3.Cross(Vector3.up, horizFwd);
        Vector3 origin = cam.transform.position + horizRight * cfg.originOffset.x + Vector3.up * cfg.originOffset.y + horizFwd * cfg.originOffset.z;
        go.transform.SetPositionAndRotation(origin, Quaternion.LookRotation(horizFwd, Vector3.up));
        material.SetTexture(WindTexId, texture);
        material.SetTexture(NoiseTexId, noiseTexture);
        material.SetFloat(WindTimeId, localTime);
        material.SetFloat(ProgressId, progress);
        material.SetFloat(BottomRadiusId, cfg.bottomRadius);
        material.SetFloat(InnerJitterId, cfg.innerJitter);
        material.SetFloat(CenterDepthId, cfg.centerDepth);
        material.SetFloat(TopRadiusId, cfg.topRadius);
        material.SetFloat(HeightId, cfg.height);
        material.SetFloat(ArcAngleDegId, cfg.arcAngleDeg);
        material.SetFloat(DepthScaleId, cfg.depthScale);
        material.SetFloat(FlattenAmountId, cfg.flattenAmount);
        material.SetFloat(SpeedId, cfg.speed);
        material.SetFloat(WideTileUId, cfg.wideTileU);
        material.SetFloat(FineTileUId, cfg.fineTileU);
        material.SetFloat(WideStrengthId, cfg.wideStrength);
        material.SetFloat(CloudStrengthId, cfg.cloudStrength);
        material.SetFloat(DetailStrengthId, cfg.detailStrength);
        material.SetFloat(FineStrengthId, cfg.fineStrength);
        material.SetFloat(MistStrengthId, cfg.mistStrength);
        material.SetFloat(CutThresholdId, cfg.cutThreshold);
        material.SetColor(NearColorId, cfg.nearColor);
        material.SetColor(FarColorId, cfg.farColor);
        material.SetFloat(OpacityId, cfg.opacity);
        if (!renderer.enabled) renderer.enabled = true;
    }
}
