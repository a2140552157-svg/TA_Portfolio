using UnityEngine;
using UnityEngine.Rendering;
#if UNITY_EDITOR
using UnityEditor;
#endif

/// <summary>
/// 方案 B：多层螺旋漏斗伪体积云洞（单 Draw Call 合并多层套娃漏斗 + 真实高空云层穹顶模式 + 动态陨石烤亮联动）：
/// - 开启 Overhead Sky Dome（默认）时：置于真正的高空云层海拔（默认 1500m，可调至 4000m），
///   并按海拔自动等比保持天空视角张角（视角恒定宏大，放到几千米高空绝不缩成小饼），
///   配合无限包围盒 + 顶点防远裁切面钳制与 Transparent-100 队列，保证：
///   1) 永远在天上（不糊脸、不随地面走动剧烈偏移、呈现真实云层视差）；
///   2) 永远不被 FarClip=1000 裁掉，同时严格被山体/建筑遮挡；
///   3) YHSmoke 陨石永远清晰地绘制在云层前方，从天上炽金涡眼一路坠落。
/// </summary>
[ExecuteAlways]
[DisallowMultipleComponent]
[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
public sealed class VortexCloudTunnel : MonoBehaviour
{
    [Header("高空云层穹顶模式（自由仰望看陨石坠落）")]
    [Tooltip("开启：水平置于真正的高空云层并向下弯成巨型天穹；关闭：保留局部 +Z 朝向手动摆放")]
    public bool overheadSkyDome = true;

    [Tooltip("自动把高空云眼 XZ 对齐到陨石（YHSmoke）正上方并悬停在 Cloud Altitude 海拔；取消勾选可手动拖拽摆放天空方位")]
    public bool anchorOverMeteor = true;

    [Tooltip("云洞所在的真实天空海拔高度（米，默认 1500m 高空云层；几何体会自动按海拔等比缩放以保持宏大视角）")]
    [Range(200f, 4000f)] public float cloudAltitude = 1500f;

    [Tooltip("天空视角大小倍率（按 Cloud Altitude 自动适配透视张角，1.0 = 仰望遮天蔽日的巨型台风眼）")]
    [Range(0.3f, 3.0f)] public float apparentSkySize = 1.0f;

    [Tooltip("外圈风暴云幕铺展跨度（相对于海拔的倍率；4.2 = 1500m 高空铺展 6.3km 半径包裹整片天空）")]
    [Range(1.5f, 8.0f)] public float skyCanopySpan = 4.2f;

    [Tooltip("外围云幕向远方地平线自然下垂的比例（0.72 = 垂至天际线上方不穿地，彻底消除悬空圆盘感）")]
    [Range(0f, 0.92f)] public float domeDroopRatio = 0.72f;

    [Tooltip("径向非线性分布指数（保持中心炽金洞眼聚焦立体，同时将外圈暗云与紫雾拉阔覆盖全天）")]
    [Range(1.2f, 4.0f)] public float canopyRadialCurve = 2.55f;

    [Header("多层漏斗隧道基准几何（单 Draw Call 合并）")]
    [Tooltip("套娃云壁层数（6~10 层兼顾立体深井感与极低开销，始终保持 1 个 Draw Call）")]
    [Range(2, 16)] public int layerCount = 10;

    [Tooltip("最深处中心空洞基准半径（高空模式会按海拔自动等比放大保持视角）")]
    [Range(1f, 40f)] public float coreHoleRadius = 7.5f;

    [Tooltip("最前层洞口相比深处的喇叭张开基准增量")]
    [Range(0f, 80f)] public float mouthExpand = 18f;

    [Tooltip("手动模式下的云壁宽度（高空模式自动由 Sky Canopy Span 驱动）")]
    [Range(4f, 120f)] public float wallWidth = 38f;

    [Tooltip("云洞隧道基准纵深（高空模式自动按海拔等比放大成千米级积雨云深井）")]
    [Range(4f, 200f)] public float tunnelDepth = 62f;

    [Tooltip("漏斗张角指数（>1 呈深邃喇叭口收束）")]
    [Range(0.5f, 3.0f)] public float funnelCurve = 1.65f;

    [Tooltip("单层筒壁纵深延展系数（把平环弯曲成首尾咬合的连续漏斗筒壁，彻底消除层间断层感）")]
    [Range(0f, 1.5f)] public float sleeveOverlap = 0.85f;

    [Tooltip("云唇卷边弧度厚度（赋予每一层立体碗状曲度，缓解侧视纸片感）")]
    [Range(0f, 18f)] public float lipRollDepth = 5.5f;

    [Tooltip("层间径向波浪隆起幅度（让相邻层积云高低交错咬合）")]
    [Range(0f, 10f)] public float waveRelief = 2.6f;

    [Header("网格细分")]
    [Range(24, 96)] public int radialSegments = 56;
    [Range(4, 24)] public int ringSegments = 10;

    [Header("动态陨石烤亮联动（可选）")]
    [Tooltip("拖入 YHSmoke（或任意主陨石），陨石靠近云壁时会实时把附近云檐烤出熔金透光")]
    public Transform meteorLightTarget;

    [Tooltip("为空时自动在场景里查找名为 YHSmoke 的物体作为动态烤亮光源")]
    public bool autoFindYHSmoke = true;

    private static readonly int IdMeteorLightPos = Shader.PropertyToID("_MeteorLightPos");
    private const string DefaultMatGuid = "f4d5e6a7b8c94012d3456789abcdef02";

    private MeshFilter meshFilter;
    private MeshRenderer meshRenderer;
    private Mesh runtimeMesh;
    private MaterialPropertyBlock mpb;
    private bool meshDirty = true;
    private bool hasAutoSearched;
    private bool mpbActive;
    private Vector3 lastMeteorPos = new Vector3(float.NaN, float.NaN, float.NaN);

    private void OnEnable()
    {
        EnsureComponents();
        ConfigureRenderer();
        AssignDefaultMaterialIfMissing();
        RebuildMesh();
        SyncMeteorAndAnchor();
    }

    private void OnValidate()
    {
        cloudAltitude = Mathf.Clamp(cloudAltitude, 200f, 4000f);
        apparentSkySize = Mathf.Clamp(apparentSkySize, 0.3f, 3.0f);
        skyCanopySpan = Mathf.Clamp(skyCanopySpan, 1.5f, 8.0f);
        domeDroopRatio = Mathf.Clamp(domeDroopRatio, 0f, 0.92f);
        canopyRadialCurve = Mathf.Clamp(canopyRadialCurve, 1.2f, 4.0f);
        layerCount = Mathf.Clamp(layerCount, 2, 16);
        coreHoleRadius = Mathf.Clamp(coreHoleRadius, 1f, 40f);
        mouthExpand = Mathf.Clamp(mouthExpand, 0f, 80f);
        wallWidth = Mathf.Clamp(wallWidth, 4f, 120f);
        tunnelDepth = Mathf.Clamp(tunnelDepth, 4f, 200f);
        funnelCurve = Mathf.Clamp(funnelCurve, 0.5f, 3f);
        sleeveOverlap = Mathf.Clamp(sleeveOverlap, 0f, 1.5f);
        radialSegments = Mathf.Clamp(radialSegments, 24, 96);
        ringSegments = Mathf.Clamp(ringSegments, 4, 24);
        meshDirty = true;
    }

    private void Update()
    {
        if (meshDirty || runtimeMesh == null)
        {
            EnsureComponents();
            RebuildMesh();
        }
        SyncMeteorAndAnchor();
    }

    private void OnDestroy()
    {
        if (runtimeMesh != null)
        {
            if (Application.isPlaying) Destroy(runtimeMesh);
            else DestroyImmediate(runtimeMesh);
            runtimeMesh = null;
        }
    }

    [ContextMenu("一键置于 YHSmoke 正上方高空云层")]
    public void SnapOverMeteorNow()
    {
        overheadSkyDome = true;
        anchorOverMeteor = true;
        hasAutoSearched = false;
        meshDirty = true;
        EnsureComponents();
        RebuildMesh();
        SyncMeteorAndAnchor();
    }

    private void EnsureComponents()
    {
        if (meshFilter == null) meshFilter = GetComponent<MeshFilter>();
        if (meshRenderer == null) meshRenderer = GetComponent<MeshRenderer>();
    }

    private void ConfigureRenderer()
    {
        if (meshRenderer == null) return;
        meshRenderer.shadowCastingMode = ShadowCastingMode.Off;
        meshRenderer.receiveShadows = false;
        meshRenderer.lightProbeUsage = LightProbeUsage.Off;
        meshRenderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
        meshRenderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
    }

    private void AssignDefaultMaterialIfMissing()
    {
#if UNITY_EDITOR
        if (meshRenderer != null && meshRenderer.sharedMaterial == null)
        {
            string path = AssetDatabase.GUIDToAssetPath(DefaultMatGuid);
            if (!string.IsNullOrEmpty(path))
            {
                Material mat = AssetDatabase.LoadAssetAtPath<Material>(path);
                if (mat != null) meshRenderer.sharedMaterial = mat;
            }
        }
#endif
    }

    private void SyncMeteorAndAnchor()
    {
        if (meshRenderer == null) return;

        if (meteorLightTarget == null && autoFindYHSmoke && !hasAutoSearched)
        {
            hasAutoSearched = true;
            GameObject go = GameObject.Find("YHSmoke");
            if (go != null) meteorLightTarget = go.transform;
        }

        // 高空云层自动锚定：把云洞眼置于陨石下落正上方 cloudAltitude 高空（不跟随陨石下坠）
        if (overheadSkyDome && anchorOverMeteor && meteorLightTarget != null)
        {
            Vector3 mPos = meteorLightTarget.position;
            Vector3 desiredPos = new Vector3(mPos.x, cloudAltitude, mPos.z);
            if ((transform.position - desiredPos).sqrMagnitude > 1e-4f)
                transform.position = desiredPos;
            if (Quaternion.Angle(transform.rotation, Quaternion.identity) > 0.01f)
                transform.rotation = Quaternion.identity;
        }

        if (meteorLightTarget == null || !meteorLightTarget.gameObject.activeInHierarchy)
        {
            if (mpbActive)
            {
                meshRenderer.SetPropertyBlock(null);
                mpbActive = false;
                lastMeteorPos = new Vector3(float.NaN, float.NaN, float.NaN);
            }
            return;
        }

        Vector3 p = meteorLightTarget.position;
        if (mpbActive && (p - lastMeteorPos).sqrMagnitude < 1e-6f)
            return;

        if (mpb == null) mpb = new MaterialPropertyBlock();
        mpb.SetVector(IdMeteorLightPos, new Vector4(p.x, p.y, p.z, 1f));
        meshRenderer.SetPropertyBlock(mpb);
        lastMeteorPos = p;
        mpbActive = true;
    }

    private void RebuildMesh()
    {
        EnsureComponents();
        meshDirty = false;

        int effRings = overheadSkyDome ? Mathf.Max(ringSegments, 14) : ringSegments;
        int cols = radialSegments + 1;
        int rows = effRings + 1;
        int wallVertsPerLayer = cols * rows;
        int wallIdxPerLayer = radialSegments * effRings * 6;

        int totalVerts = wallVertsPerLayer * layerCount;
        int totalIdx = wallIdxPerLayer * layerCount;

        Vector3[] verts = new Vector3[totalVerts];
        Vector2[] uvs = new Vector2[totalVerts];
        Color32[] cols32 = new Color32[totalVerts];
        int[] indices = new int[totalIdx];

        int vCur = 0;
        int iCur = 0;

        // 视角恒定缩放（Altitude-Proportional Sky Scaling）：
        // 放到 1500m~4000m 真正高空云层时自动按海拔等比放大，透视张角恒定宏大，绝不缩成远处小圆点！
        float skyScale = overheadSkyDome ? (cloudAltitude / 100f) * apparentSkySize : 1f;
        float effCoreHoleR = coreHoleRadius * skyScale;
        float effMouthExpand = mouthExpand * skyScale;
        float effTunnelDepth = tunnelDepth * skyScale;
        float effLipRoll = lipRollDepth * skyScale;
        float effWaveRelief = waveRelief * skyScale;

        float layerSpacing = layerCount > 1 ? effTunnelDepth / (layerCount - 1) : effTunnelDepth * 0.25f;
        float sleeveSpan = layerSpacing * sleeveOverlap;
        float mouthRefR = effCoreHoleR + effMouthExpand;
        float effCanopyR = overheadSkyDome
            ? Mathf.Max(cloudAltitude * skyCanopySpan, mouthRefR + wallWidth * skyScale)
            : mouthRefR + wallWidth;
        float effDomeDroop = overheadSkyDome ? cloudAltitude * domeDroopRatio : 0f;

        for (int L = 0; L < layerCount; L++)
        {
            // depth01: 0 = 最深最高处炽金涡眼，1 = 最靠地面视角的外围暗紫风暴云幕
            float depth01 = layerCount > 1 ? (float)L / (layerCount - 1) : 1f;
            float axisBase = Mathf.Lerp(effTunnelDepth, 0f, depth01);
            float innerR = effCoreHoleR + Mathf.Pow(depth01, funnelCurve) * effMouthExpand;
            float outerR = overheadSkyDome
                ? innerR + (effCanopyR - mouthRefR) * Mathf.Lerp(0.74f, 1.08f, depth01)
                : innerR + wallWidth * Mathf.Lerp(0.72f, 1.22f, depth01);

            float seed = Mathf.Repeat(L * 0.381966f + 0.13f, 1f);
            float layerWeight = Mathf.Lerp(0.90f, 1.0f, depth01);

            byte depthB = (byte)Mathf.RoundToInt(depth01 * 255f);
            byte seedB = (byte)Mathf.RoundToInt(seed * 255f);
            byte weightB = (byte)Mathf.RoundToInt(layerWeight * 255f);
            Color32 c = new Color32(depthB, seedB, weightB, 255);

            float radialPow = overheadSkyDome ? canopyRadialCurve : 1.08f;
            int layerStart = vCur;

            for (int j = 0; j < rows; j++)
            {
                float v = (float)j / effRings;
                float r = Mathf.Lerp(innerR, outerR, Mathf.Pow(v, radialPow));

                float tunnelSlope = (1f - v) * sleeveSpan;
                float rollAxis = -Mathf.Sin(v * Mathf.PI * 0.88f) * effLipRoll * (0.65f + 0.35f * depth01);

                // 天穹下垂曲率：所有层共享同一按世界半径计算的弧面函数，层间零穿插且自然包向远方天际线
                float droopAxis = 0f;
                if (overheadSkyDome && effDomeDroop > 0.01f)
                {
                    float outerT = Mathf.Clamp01((r - mouthRefR) / Mathf.Max(effCanopyR - mouthRefR, 1f));
                    droopAxis = -Mathf.Pow(outerT, 1.55f) * effDomeDroop;
                }

                for (int i = 0; i < cols; i++)
                {
                    float u = (float)i / radialSegments;
                    float ang = u * Mathf.PI * 2f;
                    float cosA = Mathf.Cos(ang);
                    float sinA = Mathf.Sin(ang);

                    float wave = (Mathf.Sin(ang * 3f + L * 1.9f) * 0.55f + Mathf.Cos(ang * 5f - L * 2.7f) * 0.30f + Mathf.Sin(ang * 8f + L * 4.1f) * 0.15f)
                               * effWaveRelief * Mathf.Sin(v * Mathf.PI);

                    float axisCoord = axisBase + tunnelSlope + rollAxis + droopAxis + wave;

                    verts[vCur] = overheadSkyDome
                        ? new Vector3(cosA * r, axisCoord, sinA * r)
                        : new Vector3(cosA * r, sinA * r, axisCoord);

                    uvs[vCur] = new Vector2(u, v);
                    cols32[vCur] = c;
                    vCur++;
                }
            }

            for (int j = 0; j < effRings; j++)
            {
                int rowA = layerStart + j * cols;
                int rowB = rowA + cols;
                for (int i = 0; i < radialSegments; i++)
                {
                    int v00 = rowA + i, v10 = v00 + 1, v01 = rowB + i, v11 = v01 + 1;
                    indices[iCur++] = v00; indices[iCur++] = v01; indices[iCur++] = v10;
                    indices[iCur++] = v10; indices[iCur++] = v01; indices[iCur++] = v11;
                }
            }
        }

        if (runtimeMesh == null)
        {
            runtimeMesh = new Mesh { name = "VortexCloudTunnel_Procedural" };
            runtimeMesh.hideFlags = HideFlags.DontSaveInEditor | HideFlags.DontSaveInBuild;
        }
        else
        {
            runtimeMesh.Clear();
        }

        runtimeMesh.vertices = verts;
        runtimeMesh.uv = uvs;
        runtimeMesh.colors32 = cols32;
        runtimeMesh.triangles = indices;

        if (overheadSkyDome)
        {
            // 高空天幕防 CPU 视锥远裁切：即便云层在 1500m~4000m 高空、相机 FarClip 只有 1000m，也绝不会被误剔除
            runtimeMesh.bounds = new Bounds(Vector3.zero, new Vector3(100000f, 100000f, 100000f));
        }
        else
        {
            runtimeMesh.RecalculateBounds();
        }

        meshFilter.sharedMesh = runtimeMesh;
    }
}
