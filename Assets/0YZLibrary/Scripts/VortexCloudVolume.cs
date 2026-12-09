using UnityEngine;
using UnityEngine.Rendering;
#if UNITY_EDITOR
using UnityEditor;
#endif

/// <summary>
/// 方案 A：局部真 3D 体积云涡洞容器（单 Draw Call 局部盒体 Raymarching）：
/// - 复用工程内置的 128³ 基础积云与 32³ 细节花菜 3D 噪声，天然蓬松、零纸片边、零描边感；
/// - 局部 +Z 朝向洞底深处奇点，局部 -Z 朝向镜头（若希望作为高空穹顶让陨石垂直落下，把物体 X 旋转设为 -90° 即可）；
/// - 直接拖拽挂载到任意空物体上即可自动生成单位盒网格与默认材质，并自动联动 YHSmoke 陨石作为动态 3D 内部点光源。
/// </summary>
[ExecuteAlways]
[DisallowMultipleComponent]
[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
public sealed class VortexCloudVolume : MonoBehaviour
{
    [Header("动态陨石 3D 内部烤亮联动（可选）")]
    [Tooltip("拖入 YHSmoke 或任意主陨石，陨石穿云时会实时在 3D 体积云内部投射熔金次表面散射")]
    public Transform meteorLightTarget;

    [Tooltip("为空时自动在场景中查找名为 YHSmoke 的物体")]
    public bool autoFindYHSmoke = true;

    [Header("编辑器辅助线框")]
    public bool drawBoundsGizmo = true;

    private static readonly int IdMeteorLightPos = Shader.PropertyToID("_MeteorLightPos");
    private const string DefaultMatGuid = "a1b2c3d4e5f64789a01234567890ab02";

    private static Mesh sharedUnitCube;
    private MeshFilter meshFilter;
    private MeshRenderer meshRenderer;
    private MaterialPropertyBlock mpb;
    private bool hasAutoSearched;
    private bool mpbActive;

    private void Reset()
    {
        // 初次挂载时给一个顺手的电影级涡洞尺寸（用户可随时自由改 Transform.localScale）
        if (transform.localScale == Vector3.one)
            transform.localScale = new Vector3(110f, 110f, 80f);
    }

    private void OnEnable()
    {
        EnsureSetup();
        SyncMeteorLight();
    }

    private void Update()
    {
        if (meshFilter == null || meshRenderer == null || meshFilter.sharedMesh == null)
            EnsureSetup();
        SyncMeteorLight();
    }

    private void EnsureSetup()
    {
        if (meshFilter == null) meshFilter = GetComponent<MeshFilter>();
        if (meshRenderer == null) meshRenderer = GetComponent<MeshRenderer>();

        if (meshFilter.sharedMesh == null)
            meshFilter.sharedMesh = GetOrCreateUnitCube();

        meshRenderer.shadowCastingMode = ShadowCastingMode.Off;
        meshRenderer.receiveShadows = false;
        meshRenderer.lightProbeUsage = LightProbeUsage.Off;
        meshRenderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
        meshRenderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;

#if UNITY_EDITOR
        if (meshRenderer.sharedMaterial == null)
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

    private void SyncMeteorLight()
    {
        if (meshRenderer == null) return;

        if (meteorLightTarget == null && autoFindYHSmoke && !hasAutoSearched)
        {
            hasAutoSearched = true;
            GameObject go = GameObject.Find("YHSmoke");
            if (go != null) meteorLightTarget = go.transform;
        }

        if (meteorLightTarget == null || !meteorLightTarget.gameObject.activeInHierarchy)
        {
            if (mpbActive)
            {
                meshRenderer.SetPropertyBlock(null);
                mpbActive = false;
            }
            return;
        }

        if (mpb == null) mpb = new MaterialPropertyBlock();
        Vector3 p = meteorLightTarget.position;
        mpb.SetVector(IdMeteorLightPos, new Vector4(p.x, p.y, p.z, 1f));
        meshRenderer.SetPropertyBlock(mpb);
        mpbActive = true;
    }

    private static Mesh GetOrCreateUnitCube()
    {
        if (sharedUnitCube != null) return sharedUnitCube;

        Mesh m = new Mesh { name = "VortexCloudVolume_UnitBox" };
        m.hideFlags = HideFlags.DontSaveInEditor | HideFlags.DontSaveInBuild;

        Vector3[] v =
        {
            new Vector3(-0.5f, -0.5f, -0.5f), new Vector3( 0.5f, -0.5f, -0.5f),
            new Vector3( 0.5f,  0.5f, -0.5f), new Vector3(-0.5f,  0.5f, -0.5f),
            new Vector3(-0.5f, -0.5f,  0.5f), new Vector3( 0.5f, -0.5f,  0.5f),
            new Vector3( 0.5f,  0.5f,  0.5f), new Vector3(-0.5f,  0.5f,  0.5f),
        };

        // 严格朝外顺时针绕序（配合 Shader Cull Front，确保从盒外和盒内都能精准渲染背面）
        int[] tris =
        {
            0, 2, 1,  0, 3, 2, // -Z (Front)
            4, 5, 6,  4, 6, 7, // +Z (Back)
            0, 1, 5,  0, 5, 4, // -Y (Bottom)
            2, 3, 7,  2, 7, 6, // +Y (Top)
            0, 4, 7,  0, 7, 3, // -X (Left)
            1, 2, 6,  1, 6, 5, // +X (Right)
        };

        m.vertices = v;
        m.triangles = tris;
        m.bounds = new Bounds(Vector3.zero, Vector3.one);
        sharedUnitCube = m;
        return sharedUnitCube;
    }

#if UNITY_EDITOR
    private void OnDrawGizmosSelected()
    {
        if (!drawBoundsGizmo) return;
        Gizmos.matrix = transform.localToWorldMatrix;
        Gizmos.color = new Color(1f, 0.55f, 0.15f, 0.55f);
        Gizmos.DrawWireCube(Vector3.zero, Vector3.one);
        // 标示 +Z 深处洞底方向
        Gizmos.color = new Color(1f, 0.85f, 0.25f, 0.85f);
        Gizmos.DrawLine(Vector3.zero, new Vector3(0f, 0f, 0.5f));
    }
#endif
}
