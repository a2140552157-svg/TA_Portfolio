using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

//--------------------气浪、风带和粒子独占材质的上传缓存--------------------
internal sealed class Stage3MaterialState
{
    readonly Dictionary<int, Vector4> values = new Dictionary<int, Vector4>(48);
    readonly Dictionary<int, Texture> textures = new Dictionary<int, Texture>(2);
    Material target;

    public void Bind(Material material)
    {
        target = material;
        values.Clear();
        textures.Clear();
    }

    bool Changed(int id, Vector4 value)
    {
        if (values.TryGetValue(id, out var previous) && previous.Equals(value)) return false;
        values[id] = value;
        return true;
    }

    public void SetFloat(int id, float value)
    {
        if (Changed(id, new Vector4(value, 0, 0, 0))) target.SetFloat(id, value);
    }

    public void SetVector(int id, Vector4 value)
    {
        if (Changed(id, value)) target.SetVector(id, value);
    }

    public void SetColor(int id, Color value)
    {
        if (Changed(id, value)) target.SetColor(id, value);
    }

    public void SetTexture(int id, Texture value)
    {
        if (textures.TryGetValue(id, out var previous) && ReferenceEquals(previous, value)) return;
        textures[id] = value;
        target.SetTexture(id, value);
    }
}

internal sealed class Stage3GroundWave
{
    readonly string objectName;
    readonly int queueOffset;

    public Stage3GroundWave(string name = "Stage3_GroundWave", int renderQueueOffset = 0)
    {
        objectName = string.IsNullOrEmpty(name) ? "Stage3_GroundWave" : name;
        queueOffset = renderQueueOffset;
    }

    internal struct Config
    {
        public Texture2D styleTexture;
        public Texture2D controlTexture;
        public Vector3 originOffset;
        public float centerGap;
        public float wingWidth;
        public float innerHeight;
        public float outerHeight;
        public float baseLift;
        public float upCurvePower;
        public float tailFadeStart, tailFadeSoftness, tailFadeNoiseAmp, tailFadeErode;
        public float sweepForward;
        public float curlBack;
        public float backLayerDepth;
        public float crestSwell;
        public float speed;
        public float styleTileU;
        public float noiseTileU;
        public float styleBalance;
        public float distortStrength;
        public float erosionStrength;
        public float regionMaskStrength;
        public float detailStrength;
        public float cutThreshold;
        public float edgeSoftness;
        public float dustFringeStrength;
        public float bottomEdgeNoise;
        public Color coreColor;
        public Color midColor;
        public Color shadowColor;
        public Color groundEdgeColor;
        public Color backDustColor;
        public float backDustOpacity;
        public float opacity;
        public float maxBrightness;
        public Color sunLightColor;
        public float sunLightIntensity, sunRimStrength, sunWrap;
        public float softDepthFade, contactGlow;
        public float bottomLightScale, topLightScale, lightStartV, lightPower;
        public bool linkMeteorHeight;
        public float meteorHighLight, meteorLowLight, meteorHighY, meteorLowY, meteorLightPower;
    }

    const int SegmentsU = 48, SegmentsV = 18;
    static readonly int ProgressId = Shader.PropertyToID("_Progress");
    static readonly int WaveTimeId = Shader.PropertyToID("_WaveTime");
    static readonly int StyleTexId = Shader.PropertyToID("_StyleTex");
    static readonly int ControlTexId = Shader.PropertyToID("_ControlTex");
    static readonly int CenterGapId = Shader.PropertyToID("_CenterGap");
    static readonly int WingWidthId = Shader.PropertyToID("_WingWidth");
    static readonly int InnerHeightId = Shader.PropertyToID("_InnerHeight");
    static readonly int OuterHeightId = Shader.PropertyToID("_OuterHeight");
    static readonly int BaseLiftId = Shader.PropertyToID("_BaseLift");
    static readonly int TailFadeParamsId = Shader.PropertyToID("_TailFadeParams");
    static readonly int UpCurvePowerId = Shader.PropertyToID("_UpCurvePower");
    static readonly int SweepForwardId = Shader.PropertyToID("_SweepForward");
    static readonly int CurlBackId = Shader.PropertyToID("_CurlBack");
    static readonly int BackLayerDepthId = Shader.PropertyToID("_BackLayerDepth");
    static readonly int CrestSwellId = Shader.PropertyToID("_CrestSwell");
    static readonly int SpeedId = Shader.PropertyToID("_Speed");
    static readonly int StyleTileUId = Shader.PropertyToID("_StyleTileU");
    static readonly int NoiseTileUId = Shader.PropertyToID("_NoiseTileU");
    static readonly int StyleBalanceId = Shader.PropertyToID("_StyleBalance");
    static readonly int DistortStrengthId = Shader.PropertyToID("_DistortStrength");
    static readonly int ErosionStrengthId = Shader.PropertyToID("_ErosionStrength");
    static readonly int RegionMaskStrengthId = Shader.PropertyToID("_RegionMaskStrength");
    static readonly int DetailStrengthId = Shader.PropertyToID("_DetailStrength");
    static readonly int CutThresholdId = Shader.PropertyToID("_CutThreshold");
    static readonly int EdgeSoftnessId = Shader.PropertyToID("_EdgeSoftness");
    static readonly int DustFringeStrengthId = Shader.PropertyToID("_DustFringeStrength");
    static readonly int BottomEdgeNoiseId = Shader.PropertyToID("_BottomEdgeNoise");
    static readonly int CoreColorId = Shader.PropertyToID("_CoreColor");
    static readonly int MidColorId = Shader.PropertyToID("_MidColor");
    static readonly int ShadowColorId = Shader.PropertyToID("_ShadowColor");
    static readonly int GroundEdgeColorId = Shader.PropertyToID("_GroundEdgeColor");
    static readonly int BackDustColorId = Shader.PropertyToID("_BackDustColor");
    static readonly int BackDustOpacityId = Shader.PropertyToID("_BackDustOpacity");
    static readonly int OpacityId = Shader.PropertyToID("_Opacity");
    static readonly int MeteorLightPosWSId = Shader.PropertyToID("_MeteorLightPosWS");
    static readonly int SunLightColorId = Shader.PropertyToID("_SunLightColor");
    static readonly int SunLightIntensityId = Shader.PropertyToID("_SunLightIntensity");
    static readonly int SunRimStrengthId = Shader.PropertyToID("_SunRimStrength");
    static readonly int SunWrapId = Shader.PropertyToID("_SunWrap");
    static readonly int SoftDepthId = Shader.PropertyToID("_SoftDepthFade"), ContactGlowId = Shader.PropertyToID("_ContactGlow");
    static readonly int LightGradientId = Shader.PropertyToID("_LightGradient");
    static readonly int MaxBrightnessId = Shader.PropertyToID("_MaxBrightness");
    GameObject go;
    MeshRenderer renderer;
    static Mesh sharedMesh;
    static int meshUsers;
    readonly Stage3MaterialState properties = new Stage3MaterialState();
    Mesh mesh;
    Material material;
#if UNITY_EDITOR
    Texture2D styleFallback, controlFallback;
#endif

    //--------------------静态参数网格，后层双翼先绘制--------------------
    static Mesh BuildMesh()
    {
        const int stride = SegmentsU + 1, count = 4 * stride * (SegmentsV + 1);
        var vertices = new Vector3[count];
        var uv = new List<Vector4>(count);
        var indices = new int[4 * SegmentsU * SegmentsV * 6];
        int cursor = 0;
        for (int layer = 1; layer >= 0; layer--)
        for (int wing = -1; wing <= 1; wing += 2)
        for (int y = 0; y <= SegmentsV; y++)
        for (int x = 0; x <= SegmentsU; x++)
        {
            int i = uv.Count;
            float u = (float)x / SegmentsU, v = (float)y / SegmentsV;
            vertices[i] = new Vector3(u - 0.5f, v, layer);
            uv.Add(new Vector4(u, v, layer, wing));
            if (x == SegmentsU || y == SegmentsV) continue;
            indices[cursor++] = i;
            indices[cursor++] = i + stride;
            indices[cursor++] = i + 1;
            indices[cursor++] = i + 1;
            indices[cursor++] = i + stride;
            indices[cursor++] = i + stride + 1;
        }
        var result = new Mesh { name = "Stage3_GroundWave", hideFlags = HideFlags.HideAndDontSave };
        result.vertices = vertices;
        result.SetUVs(0, uv);
        result.SetTriangles(indices, 0, false);
        result.bounds = new Bounds(Vector3.zero, Vector3.one * 460f);
        result.UploadMeshData(true);
        return result;
    }

    bool EnsureMesh(MonoBehaviour host)
    {
        if (!go || !renderer || !material || !mesh)
        {
            Dispose();
            Shader shader = Resources.Load<Shader>("Stage3GroundWave");
            if (!shader) shader = Shader.Find("0YZLibrary/Stage3GroundWave");
            if (!shader) return false;
            go = new GameObject(objectName) { hideFlags = HideFlags.HideAndDontSave, layer = host.gameObject.layer };
            if (!sharedMesh)
            {
                sharedMesh = BuildMesh();
                meshUsers = 0;
            }
            mesh = sharedMesh;
            meshUsers++;
            material = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            properties.Bind(material);
            if (queueOffset != 0) material.renderQueue = shader.renderQueue + queueOffset;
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
    public float LastMeteorBottomY { get; private set; } = 0.7f;
    public float LastMeteorLightMul { get; private set; } = 1f;

    internal static float ComputeMeteorBottomViewportY(Camera cam, CloudEyeScreenSpaceMeteor giant)
    {
        if (!cam || !giant) return 0.7f;
        Vector3 c = cam.transform.InverseTransformDirection(giant.CurrentWorldCenter - cam.transform.position);
        float r = giant.CurrentWorldRadius;
        if (cam.orthographic)
            return 0.5f + (c.y - r) / Mathf.Max(0.0001f, 2f * cam.orthographicSize);
        float distYZ = Mathf.Max(0.0001f, new Vector2(c.y, c.z).magnitude);
        float angle = Mathf.Atan2(c.y, c.z);
        float arc = Mathf.Asin(Mathf.Clamp01(r / distYZ));
        float halfFov = cam.fieldOfView * 0.5f * Mathf.Deg2Rad;
        float bottomAngle = Mathf.Clamp(angle - arc, -halfFov * 1.25f, halfFov * 1.25f);
        return 0.5f + Mathf.Tan(bottomAngle) / Mathf.Max(0.0001f, 2f * Mathf.Tan(halfFov));
    }

    public void SetWaveTime(float waveTime)
    {
        if (material) properties.SetFloat(WaveTimeId, waveTime);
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
        if (mesh && ReferenceEquals(mesh, sharedMesh) && --meshUsers == 0)
        {
            Release(sharedMesh);
            sharedMesh = null;
        }
        properties.Bind(null);
        Release(material);
        go = null;
        renderer = null;
        mesh = null;
        material = null;
    }

    //--------------------第三镜局部时间与相机水平基底--------------------
    public void Update(MonoBehaviour host, Camera cam, Vector3 stablePos, Vector3 horizFwd, CloudEyeScreenSpaceMeteor giant, float bottomY, float localTime, float progress, in Config cfg)
    {
        if (cfg.opacity == 0f) { Hide(); return; }
        Texture2D styleTexture = cfg.styleTexture, controlTexture = cfg.controlTexture;
#if UNITY_EDITOR
        if (!styleTexture)
        {
            if (!styleFallback) styleFallback = UnityEditor.AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/0YZLibrary/Textures/wind/T_ShockwaveStyle_RGBA.png");
            styleTexture = styleFallback;
        }
        if (!controlTexture)
        {
            if (!controlFallback) controlFallback = UnityEditor.AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/0YZLibrary/Textures/wind/T_ShockwaveControl_RGBA.png");
            controlTexture = controlFallback;
        }
#endif
        if (!cam || !styleTexture || !controlTexture || !EnsureMesh(host))
        {
            Hide();
            return;
        }
        Vector3 horizRight = Vector3.Cross(Vector3.up, horizFwd);
        Vector3 origin = stablePos + horizRight * cfg.originOffset.x + Vector3.up * cfg.originOffset.y + horizFwd * cfg.originOffset.z;
        go.transform.SetPositionAndRotation(origin, Quaternion.LookRotation(horizFwd, Vector3.up));
        Vector3 lightPosWS = giant ? giant.CurrentWorldCenter - Vector3.up * (giant.CurrentWorldRadius * 0.55f)
            : stablePos + horizFwd * 40f + Vector3.up * 65f;
        float meteorLightMul = 1f;
        if (cfg.linkMeteorHeight && giant)
        {
            float highY = Mathf.Max(cfg.meteorHighY, cfg.meteorLowY + 0.02f);
            float t = Mathf.Clamp01((highY - bottomY) / (highY - cfg.meteorLowY));
            meteorLightMul = Mathf.Lerp(cfg.meteorHighLight, cfg.meteorLowLight, Mathf.Pow(t, Mathf.Max(0.2f, cfg.meteorLightPower)));
        }
        LastMeteorBottomY = bottomY;
        LastMeteorLightMul = meteorLightMul;
        properties.SetVector(MeteorLightPosWSId, new Vector4(lightPosWS.x, lightPosWS.y, lightPosWS.z, meteorLightMul));
        properties.SetColor(SunLightColorId, cfg.sunLightColor);
        properties.SetFloat(SunLightIntensityId, cfg.sunLightIntensity);
        properties.SetFloat(SunRimStrengthId, cfg.sunRimStrength);
        properties.SetFloat(SunWrapId, cfg.sunWrap);
        properties.SetFloat(SoftDepthId, cfg.softDepthFade);
        properties.SetFloat(ContactGlowId, cfg.contactGlow);
        properties.SetVector(LightGradientId, new Vector4(cfg.bottomLightScale, cfg.topLightScale, cfg.lightStartV, cfg.lightPower));
        SetWaveTime(localTime);
        properties.SetFloat(ProgressId, progress);
        properties.SetTexture(StyleTexId, styleTexture);
        properties.SetTexture(ControlTexId, controlTexture);
        properties.SetFloat(CenterGapId, cfg.centerGap);
        properties.SetFloat(WingWidthId, cfg.wingWidth);
        properties.SetFloat(InnerHeightId, cfg.innerHeight);
        properties.SetFloat(OuterHeightId, cfg.outerHeight);
        properties.SetFloat(BaseLiftId, cfg.baseLift);
        properties.SetFloat(UpCurvePowerId, cfg.upCurvePower);
        properties.SetVector(TailFadeParamsId, new Vector4(cfg.tailFadeStart > 0f ? cfg.tailFadeStart : 1f, cfg.tailFadeSoftness, cfg.tailFadeNoiseAmp, cfg.tailFadeErode));
        properties.SetFloat(SweepForwardId, cfg.sweepForward);
        properties.SetFloat(CurlBackId, cfg.curlBack);
        properties.SetFloat(BackLayerDepthId, cfg.backLayerDepth);
        properties.SetFloat(CrestSwellId, cfg.crestSwell);
        properties.SetFloat(SpeedId, cfg.speed);
        properties.SetFloat(StyleTileUId, cfg.styleTileU);
        properties.SetFloat(NoiseTileUId, cfg.noiseTileU);
        properties.SetFloat(StyleBalanceId, cfg.styleBalance);
        properties.SetFloat(DistortStrengthId, cfg.distortStrength);
        properties.SetFloat(ErosionStrengthId, cfg.erosionStrength);
        properties.SetFloat(RegionMaskStrengthId, cfg.regionMaskStrength);
        properties.SetFloat(DetailStrengthId, cfg.detailStrength);
        properties.SetFloat(CutThresholdId, cfg.cutThreshold);
        properties.SetFloat(EdgeSoftnessId, cfg.edgeSoftness);
        properties.SetFloat(DustFringeStrengthId, cfg.dustFringeStrength);
        properties.SetFloat(BottomEdgeNoiseId, cfg.bottomEdgeNoise);
        properties.SetColor(CoreColorId, cfg.coreColor);
        properties.SetColor(MidColorId, cfg.midColor);
        properties.SetColor(ShadowColorId, cfg.shadowColor);
        properties.SetColor(GroundEdgeColorId, cfg.groundEdgeColor);
        properties.SetColor(BackDustColorId, cfg.backDustColor);
        properties.SetFloat(BackDustOpacityId, cfg.backDustOpacity);
        properties.SetFloat(OpacityId, cfg.opacity);
        properties.SetFloat(MaxBrightnessId, cfg.maxBrightness);
        if (!renderer.enabled) renderer.enabled = true;
    }
}
