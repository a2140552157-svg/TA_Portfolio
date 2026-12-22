using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
#if UNITY_EDITOR
using UnityEditor;
#endif

[ExecuteAlways,DisallowMultipleComponent,RequireComponent(typeof(CloudEyeScreenSpaceMeteor))]
public sealed class MeteorReentryVaporShell : MonoBehaviour
{
    [System.Serializable]
    public class LayerConfig
    {
        [InspectorName("启用")] public bool enabled = true;
        [InspectorName("基础半径"),Range(1,1.5f)] public float radiusScale;
        [InspectorName("外翻幅度"),Range(0,0.6f)] public float flareAmount;
        [InspectorName("外翻幂次"),Range(1,5)] public float flarePower;
        [InspectorName("覆盖极角"),Range(30,165)] public float maxPolarAngleDeg;
        [InspectorName("层透明度"),Range(0,1)] public float layerOpacity;
        [InspectorName("波浪速度")] public float waveSpeed;
        [InspectorName("波数"),Range(1,10)] public float waveCount;
        [InspectorName("拉丝速度")] public float streakSpeed;
        [InspectorName("周向拉丝密度"),Min(1)] public float streakTilingU;
        [InspectorName("纵向拉丝密度"),Min(0.1f)] public float streakTilingV;
        [InspectorName("顶点起伏"),Range(0,0.08f)] public float vertexWaveAmp;
        [InspectorName("相位偏移")] public float phaseOffset;
        [Header("顶部淡出（0 为底端，1 为本层顶端）")]
        [InspectorName("开始淡出"),Range(0,0.99f)] public float topFadeStart;
        [InspectorName("完全淡出"),Range(0.01f,1)] public float topFadeEnd;
    }
    [Header("总控")]
    [InspectorName("启用气浪壳")] public bool enableVapor = true;
    [InspectorName("编辑器强制预览")] public bool previewInEditor;
    [InspectorName("第二境淡入时长"),Min(0)] public float stage2FadeInDuration = 0.18f;
    [InspectorName("总透明度"),Range(0,1)] public float globalOpacity = 0.9f;
    [InspectorName("总流速倍率")] public float flowSpeed = 1;
    [InspectorName("气流倾斜角")] public Vector3 airflowTiltEuler;
    [InspectorName("前景体积云遮挡强度"),Range(0,2)] public float frontCloudOcclusion = 1;
    [InspectorName("前云边缘穿丝保留度"),Range(0,1)] public float frontCloudPenetration = 0.18f;
    [Header("风格与配色")]
    [InspectorName("主体亮白色"),ColorUsage(false,true)] public Color mainColor = new Color(1.6f,1.58f,1.52f);
    [InspectorName("薄纱乳白色")] public Color shadowTint = new Color(0.84f,0.87f,0.93f);
    [InspectorName("底部压缩核白金色"),ColorUsage(false,true)] public Color bottomCoreColor = new Color(3,2.55f,1.86f);
    [InspectorName("岩浆边缘暖橙透光色"),ColorUsage(false,true)] public Color warmEdgeTint = new Color(1.8f,0.65f,0.28f);
    [InspectorName("最外圈边缘橙光 (HDR)"),ColorUsage(false,true)] public Color outerRimColor = new Color(5.5f,1.35f,0.02f,1f);
    [InspectorName("底部压缩核高度"),Range(0.01f,1)] public float bottomCoreHeight = 0.29f;
    [InspectorName("压缩核强度"),Range(0,3)] public float bottomCoreStrength = 1;
    [InspectorName("边缘气膜幂次"),Range(0.1f,6)] public float fresnelPower = 1.65f;
    [InspectorName("边缘气膜强度"),Range(0,5)] public float fresnelStrength = 2.6f;
    [InspectorName("正面透岩浆通透度"),Range(0,1)] public float centerTransparency = 0.79f;
    [InspectorName("气浪噪声贴图 (R扭曲 G拉丝 B侵蚀)")] public Texture2D vaporNoiseMap;
    [Header("径向光束")]
    [InspectorName("丝绸汽波纹理 (留空关闭径向光束)")] public Texture2D waveRibbonMap;
    [InspectorName("丝绸角度重复次数 (整数)"),Min(1)] public int waveRibbonTilingU = 6;
    [InspectorName("丝绸纵向拉丝重复"),Min(0.1f)] public float waveRibbonTilingV = 1.2f;
    [InspectorName("径向光束强度"),Range(0,6f)] public float waveRibbonBlend = 1.8f;
    [InspectorName("丝绸锐利度 (越小越粗实)"),Range(0.25f,4f)] public float waveRibbonPower = 1f;
    [InspectorName("径向流速"),Range(0,2)] public float raySpeed = 0.32f;
    [InspectorName("径向扰动"),Range(0,1)] public float rayWarp = 0.38f;
    [InspectorName("径向镂空"),Range(0,1)] public float rayCutoff = 0.49f;
    [Header("纬向环波")]
    [InspectorName("环波强度"),Range(0,6)] public float ringStrength = 1.55f;
    [InspectorName("外扩速度 (度/秒)"),Range(0,90)] public float ringSpeed = 17;
    [InspectorName("环间距 (度)"),Range(5,90)] public float ringSpacing = 26;
    [InspectorName("环半宽 (度)"),Range(0.1f,8)] public float ringWidth = 1.55f;
    [InspectorName("环波扰动 (度)"),Range(0,6)] public float ringWarp = 1.15f;
    [Header("气浪公共设置")]
    [InspectorName("最外圈柔边宽度"),Range(0,0.6f)] public float edgeSoftness = 0.18f;
    [InspectorName("波浪噪声周向重复"),Min(1)] public int waveNoiseTilingU = 2;
    [InspectorName("波浪噪声纵向重复"),Min(0.01f)] public float waveNoiseTilingV = 1;
    [InspectorName("波前扭曲"),Range(0,1)] public float waveDistort = 0.29f;
    [InspectorName("拉丝扭曲"),Range(0,1)] public float streakWarp = 0.08f;
    [InspectorName("三层气浪（内、中、外）")] public LayerConfig[] layers = Preset();
    [SerializeField,HideInInspector] Shader vaporShader;
    static LayerConfig[] Preset() => new[] {
        new LayerConfig { radiusScale = 1.018f, flareAmount = 0.025f, flarePower = 2.2f, maxPolarAngleDeg = 118, layerOpacity = 0.66f, waveSpeed = 1.7f, waveCount = 4, streakSpeed = 4.8f, streakTilingU = 28, streakTilingV = 2.4f, vertexWaveAmp = 0.006f, topFadeStart = 0.18f, topFadeEnd = 0.46f },
        new LayerConfig { radiusScale = 1.045f, flareAmount = 0.075f, flarePower = 1.9f, maxPolarAngleDeg = 112, layerOpacity = 0.94f, waveSpeed = 1.1f, waveCount = 2.8f, streakSpeed = 3.6f, streakTilingU = 19, streakTilingV = 1.8f, vertexWaveAmp = 0.022f, phaseOffset = 0.32f, topFadeStart = 0.23f, topFadeEnd = 0.54f },
        new LayerConfig { radiusScale = 1.07f, flareAmount = 0.165f, flarePower = 1.6f, maxPolarAngleDeg = 102, layerOpacity = 0.61f, waveSpeed = 1.35f, waveCount = 3.3f, streakSpeed = 4, streakTilingU = 25, streakTilingV = 2.1f, vertexWaveAmp = 0.032f, phaseOffset = 0.68f, topFadeStart = 0.28f, topFadeEnd = 0.62f }
    };
    [ContextMenu("重置三层为星铁预设")]
    void ResetLayers()
    {
#if UNITY_EDITOR
        Undo.RecordObject(this,"重置气浪");
#endif
        layers = Preset();
        dirty = true;
    }
    const HideFlags Flags = HideFlags.HideAndDontSave;
    readonly MeshRenderer[] shells = new MeshRenderer[3];
    readonly Mesh[] meshes = new Mesh[3];
    readonly Material[] materials = new Material[3];
    readonly Vector4[] shapes = new Vector4[3];
    static readonly string[] Names = { "Inner_StreamShell","Mid_WaveShell","Outer_PeelSkirt" };
    const int U = 64, V = 28;
    readonly float[] fadeStarts = new float[3];
    readonly Vector2[] fadeRanges = new Vector2[3];
    Vector3 cachedTilt;
    Quaternion rotation = Quaternion.identity;
    static readonly int WaveId = Shader.PropertyToID("_Wave");
    static readonly int StreakId = Shader.PropertyToID("_Streak");
    static readonly int CoreId = Shader.PropertyToID("_Core");
    static readonly int StyleId = Shader.PropertyToID("_Style");
    static readonly int VaporNoiseMapId = Shader.PropertyToID("_VaporNoiseMap");
    static readonly int WaveRibbonMapId = Shader.PropertyToID("_WaveRibbonMap");
    static readonly int WaveRibbonId = Shader.PropertyToID("_WaveRibbon");
    static readonly int RayParamsId = Shader.PropertyToID("_RayParams");
    static readonly int RingParamsId = Shader.PropertyToID("_RingParams");
    static readonly int RingWarpId = Shader.PropertyToID("_RingWarp");
    static readonly int ShellAngleId = Shader.PropertyToID("_ShellAngle");
    static readonly int EdgeSoftnessId = Shader.PropertyToID("_EdgeSoftness");
    static readonly int WaveNoiseTilingUId = Shader.PropertyToID("_WaveNoiseTilingU");
    static readonly int WaveNoiseTilingVId = Shader.PropertyToID("_WaveNoiseTilingV");
    static readonly int WaveDistortId = Shader.PropertyToID("_WaveDistort");
    static readonly int StreakWarpId = Shader.PropertyToID("_StreakWarp");
    static readonly int MainColorId = Shader.PropertyToID("_MainColor");
    static readonly int ShadowTintId = Shader.PropertyToID("_ShadowTint");
    static readonly int BottomCoreColorId = Shader.PropertyToID("_BottomCoreColor");
    static readonly int WarmEdgeTintId = Shader.PropertyToID("_WarmEdgeTint");
    static readonly int OuterRimColorId = Shader.PropertyToID("_OuterRimColor");
    static readonly int Flow = Shader.PropertyToID("_Flow");
    Texture2D boundNoiseMap;
    Texture2D boundRibbonMap;
    Vector4 boundRibbon, boundRays, boundRings;
    float boundRingWarp;
    float boundEdgeSoftness;
    bool dirty = true, shown;
    double startTime, previewStart;
    CloudEyeScreenSpaceMeteor meteor;
    void OnValidate() => dirty = true;
    void OnEnable()
    {
        // 旧组件只补齐新增的淡出范围，保留各层已调好的参数。
        LayerConfig[] defaults = null;
        for (int i = 0; layers != null && i < layers.Length && i < 3; i++)
        {
            LayerConfig c = layers[i];
            if (c == null || c.topFadeEnd > 0) continue;
            defaults ??= Preset();
            c.topFadeStart = defaults[i].topFadeStart;
            c.topFadeEnd = defaults[i].topFadeEnd;
        }
        meteor = GetComponent<CloudEyeScreenSpaceMeteor>();
        meteor.vaporShell = this;
        if (!vaporShader) vaporShader = Shader.Find("0YZLibrary/MeteorReentryVapor");
#if UNITY_EDITOR
        previewStart = EditorApplication.timeSinceStartup;
        EditorApplication.update += AnimatePreview;
#endif
        dirty = true;
    }
#if UNITY_EDITOR
    void AnimatePreview()
    {
        if (Application.isPlaying || !enableVapor || !previewInEditor || !meteor || !meteor.enabled || !meteor.EffectiveMeteorVfxEnabled) return;
        EditorApplication.QueuePlayerLoopUpdate();
        SceneView.RepaintAll();
    }
#endif
    static void Release(Object obj)
    {
        if (!obj) return;
        if (Application.isPlaying) Destroy(obj);
        else DestroyImmediate(obj);
    }
    void OnDisable()
    {
#if UNITY_EDITOR
        EditorApplication.update -= AnimatePreview;
#endif
        if (meteor && meteor.vaporShell == this) meteor.vaporShell = null;
        Hide();
        for (int i = 0; i < 3; i++)
        {
            if (shells[i]) Release(shells[i].gameObject);
            Release(meshes[i]);
            Release(materials[i]);
            shells[i] = null;
            meshes[i] = null;
            materials[i] = null;
        }
    }
    internal void Hide()
    {
        if (!shown) return;
        shown = false;
        foreach (var shell in shells) if (shell) shell.enabled = false;
    }
    public void SyncTransformAndState(CloudEyeScreenSpaceMeteor source)
    {
        bool preview = !Application.isPlaying && previewInEditor;
        if (!source.EffectiveMeteorVfxEnabled || !enableVapor || (!preview && !source.IsStage2Active) || !source.enabled || globalOpacity <= 0 || !vaporShader)
        {
            Hide();
            return;
        }
        double now = Time.timeAsDouble;
#if UNITY_EDITOR
        if (!Application.isPlaying) now = EditorApplication.timeSinceStartup;
#endif
        if (!shown) startTime = now;
        shown = true;
        float age = preview ? (float)(now - previewStart) : source.Stage2Age ?? (float)(now - startTime);
        float fade = preview || stage2FadeInDuration <= 0 ? 1 : Mathf.SmoothStep(0,1,age / stage2FadeInDuration);
        Texture2D noiseMap = vaporNoiseMap ? vaporNoiseMap : Texture2D.grayTexture;
        if (boundNoiseMap != noiseMap) dirty = true;
        Vector4 ribbon = new Vector4(Mathf.Max(1,waveRibbonTilingU),Mathf.Max(0.05f,waveRibbonTilingV),waveRibbonMap ? Mathf.Max(0f, waveRibbonBlend) : 0f,waveRibbonPower);
        if (boundRibbonMap != waveRibbonMap || !boundRibbon.Equals(ribbon) || boundEdgeSoftness != edgeSoftness) dirty = true;
        Vector4 rays = new Vector4(raySpeed,rayWarp,rayCutoff,0);
        Vector4 rings = new Vector4(ringStrength,ringSpeed,Mathf.Max(5,ringSpacing),Mathf.Max(0.1f,ringWidth));
        if (!boundRays.Equals(rays) || !boundRings.Equals(rings) || boundRingWarp != ringWarp) dirty = true;
        if (dirty || !cachedTilt.Equals(airflowTiltEuler))
        {
            cachedTilt = airflowTiltEuler;
            rotation = Quaternion.Euler(cachedTilt);
        }
        Vector3 scale = Vector3.one * source.CurrentWorldRadius, center = source.CurrentWorldCenter;
        Quaternion shellRot = source.VaporRotationOffset * rotation;
        for (int i = 0; i < 3; i++)
        {
            LayerConfig c = layers != null && i < layers.Length ? layers[i] : null;
            if (c == null)
            {
                if (shells[i]) shells[i].enabled = false;
                continue;
            }
            if (!shells[i])
            {
                // 独立场景根节点，陨石的子级包围盒和显隐遍历都不会包含气浪。
                var go = new GameObject(Names[i]) { hideFlags = Flags, layer = gameObject.layer };
                if (go.scene != gameObject.scene) SceneManager.MoveGameObjectToScene(go,gameObject.scene);
                meshes[i] = new Mesh { name = Names[i], hideFlags = Flags };
                go.AddComponent<MeshFilter>().sharedMesh = meshes[i];
                shells[i] = go.AddComponent<MeshRenderer>();
                shells[i].shadowCastingMode = ShadowCastingMode.Off;
                shells[i].receiveShadows = false;
                shells[i].lightProbeUsage = LightProbeUsage.Off;
                shells[i].reflectionProbeUsage = ReflectionProbeUsage.Off;
                shells[i].motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
                materials[i] = new Material(vaporShader) { hideFlags = Flags, renderQueue = 3001 + i };
                shells[i].sharedMaterial = materials[i];
                shapes[i] = Vector4.zero;
                dirty = true;
            }
            var mat = materials[i];
            Vector2 range = new Vector2(c.topFadeStart,c.topFadeEnd);
            bool fadeChanged = !fadeRanges[i].Equals(range);
            if (dirty || fadeChanged)
            {
                fadeRanges[i] = range;
                fadeStarts[i] = Mathf.Min(range.x,range.y - 0.01f);
                Vector4 shape = new Vector4(c.radiusScale,c.flareAmount,c.flarePower,c.maxPolarAngleDeg);
                if (shape != shapes[i]) BuildMesh(meshes[i],c);
                // 提交完整壳面，顶部淡出交给 Shader，给第四镜环波留出上移空间。
                Mesh mesh = meshes[i];
                SubMeshDescriptor sub = mesh.GetSubMesh(0);
                int count = U * (2 * V - 1) * 3;
                if (sub.indexCount != count)
                {
                    sub.indexCount = count;
                    mesh.SetSubMesh(0,sub,MeshUpdateFlags.DontRecalculateBounds);
                }
                shapes[i] = shape;
                mat.SetVector(WaveId,new Vector4(c.waveCount,c.waveSpeed,c.vertexWaveAmp,c.phaseOffset));
                mat.SetVector(StreakId,new Vector4(Mathf.Max(1,Mathf.Round(c.streakTilingU)),c.streakTilingV,c.streakSpeed,0.19f + i * 0.045f));
                mat.SetVector(CoreId,new Vector4(bottomCoreHeight,bottomCoreStrength,fresnelPower,fresnelStrength));
                mat.SetVector(StyleId,new Vector4(1 - centerTransparency,frontCloudOcclusion,frontCloudPenetration,i == 1 ? 0.35f : 0.7f));
                mat.SetTexture(VaporNoiseMapId,noiseMap);
                mat.SetTexture(WaveRibbonMapId,waveRibbonMap ? waveRibbonMap : Texture2D.blackTexture);
                mat.SetVector(WaveRibbonId,ribbon);
                mat.SetVector(RayParamsId,rays);
                mat.SetVector(RingParamsId,rings);
                mat.SetFloat(RingWarpId,ringWarp);
                mat.SetFloat(ShellAngleId,c.maxPolarAngleDeg);
                mat.SetFloat(EdgeSoftnessId,edgeSoftness);
                mat.SetFloat(WaveNoiseTilingUId,waveNoiseTilingU);
                mat.SetFloat(WaveNoiseTilingVId,waveNoiseTilingV);
                mat.SetFloat(WaveDistortId,waveDistort);
                mat.SetFloat(StreakWarpId,streakWarp);
                mat.SetColor(MainColorId,mainColor);
                mat.SetColor(ShadowTintId,shadowTint);
                mat.SetColor(BottomCoreColorId,bottomCoreColor);
                mat.SetColor(WarmEdgeTintId,warmEdgeTint);
                mat.SetColor(OuterRimColorId,outerRimColor);
            }
            shells[i].enabled = c.enabled && fade * c.layerOpacity > 0;
            if (!shells[i].enabled) continue;
            Transform tr = shells[i].transform;
            tr.SetPositionAndRotation(center,shellRot);
            tr.localScale = scale;
            mat.SetVector(Flow,new Vector4(age * flowSpeed,fade * globalOpacity * c.layerOpacity,fadeStarts[i],c.topFadeEnd));
        }
        boundNoiseMap = noiseMap;
        boundRibbonMap = waveRibbonMap;
        boundRibbon = ribbon;
        boundRays = rays;
        boundRings = rings;
        boundRingWarp = ringWarp;
        boundEdgeSoftness = edgeSoftness;
        dirty = false;
    }
    //--------------------从南极向上展开，按径向导数修正外翻法线--------------------
    static void BuildMesh(Mesh mesh,LayerConfig c)
    {
        const int stride = U + 1;
        var pos = new Vector3[stride * (V + 1)];
        var normals = new Vector3[pos.Length];
        var uv = new Vector2[pos.Length];
        var indices = new int[U * (2 * V - 1) * 3];
        float angle = c.maxPolarAngleDeg * Mathf.Deg2Rad;
        int k = 0;
        for (int j = 0; j <= V; j++)
        {
            float v = (float)j / V, s = Mathf.Sin(v * angle), y = -Mathf.Cos(v * angle);
            float r = c.radiusScale + c.flareAmount * Mathf.Pow(v,c.flarePower);
            float dr = j == 0 ? 0 : c.flareAmount * c.flarePower * Mathf.Pow(v,c.flarePower - 1) / angle;
            for (int i = 0; i <= U; i++)
            {
                int a = j * stride + i, b = a - stride;
                float phi = (i % U) * (2 * Mathf.PI / U);
                Vector3 radial = new Vector3(Mathf.Cos(phi),0,Mathf.Sin(phi));
                Vector3 n = radial * s + Vector3.up * y;
                pos[a] = r * n;
                normals[a] = (r * n - dr * (Vector3.up * s - radial * y)).normalized;
                uv[a] = new Vector2((float)i / U,v);
                if (j == 0 || i == 0) continue;
                indices[k++] = b; indices[k++] = a - 1; indices[k++] = a;
                if (j == 1) continue;
                indices[k++] = b; indices[k++] = b - 1; indices[k++] = a - 1;
            }
        }
        mesh.vertices = pos;
        mesh.normals = normals;
        mesh.uv = uv;
        mesh.triangles = indices;
        var bounds = mesh.bounds;
        bounds.size *= 1.25f;
        mesh.bounds = bounds;
    }
}
