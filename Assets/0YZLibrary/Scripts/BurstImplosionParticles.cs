using UnityEngine;
using UnityEngine.Rendering;
#if UNITY_EDITOR
using UnityEditor;
#endif

/// <summary>
/// 单 DrawCall 全 GPU 粒子网格生成器（紧凑顶点布局：仅 Position + UV1 种子，零每帧 CPU 更新）。
/// </summary>
[ExecuteAlways]
[DisallowMultipleComponent]
[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
public sealed class BurstImplosionParticles : MonoBehaviour
{
    [Header("GPU Particle Mesh Settings")]
    [Tooltip("有限粒子总数（不勾选材质循环时，吸入中心后即全部消失）")]
    [Range(1, 1200)]
    public int particleCount = 280;

    public int randomSeed = 2026;

    [Tooltip("防视锥体误剔除的包围盒边长")]
    public float boundsSize = 36f;

    private Mesh generatedMesh;
    private int builtCount = -1;
    private int builtSeed = -1;
    private float builtBounds = -1f;

    private void OnEnable()
    {
        EnsureMesh(force: false);
        AssignDefaultMaterialIfMissing();
    }

    private void OnValidate()
    {
        particleCount = Mathf.Clamp(particleCount, 1, 1200);
        boundsSize = Mathf.Max(boundsSize, 4f);
#if UNITY_EDITOR
        EditorApplication.delayCall -= RefreshValidatedMesh;
        EditorApplication.delayCall += RefreshValidatedMesh;
#endif
    }

#if UNITY_EDITOR
    private void RefreshValidatedMesh()
    {
        if (this != null && isActiveAndEnabled && gameObject.scene.isLoaded) EnsureMesh(force: false);
    }
#endif

    private void OnDestroy()
    {
        if (generatedMesh != null)
        {
            if (Application.isPlaying) Destroy(generatedMesh);
            else DestroyImmediate(generatedMesh);
            generatedMesh = null;
        }
    }

    public void EnsureMesh(bool force)
    {
        var mf = GetComponent<MeshFilter>();
        if (mf == null) return;

        if (!force && generatedMesh != null && mf.sharedMesh == generatedMesh
            && builtCount == particleCount && builtSeed == randomSeed && Mathf.Approximately(builtBounds, boundsSize))
        {
            return;
        }

        generatedMesh = BuildQuadMesh(generatedMesh, particleCount, randomSeed, boundsSize, "BurstImplosionParticles_GPUMesh");
        if (Application.isPlaying)
        {
            generatedMesh.UploadMeshData(markNoLongerReadable: true);
        }

        mf.sharedMesh = generatedMesh;

        builtCount = particleCount;
        builtSeed = randomSeed;
        builtBounds = boundsSize;
    }

    internal static Mesh BuildQuadMesh(Mesh target, int particleCount, int randomSeed, float boundsSize, string meshName)
    {
        if (target == null) target = new Mesh { name = meshName, hideFlags = HideFlags.DontSave };
        else target.Clear();
        int vCount = particleCount * 4;
        int iCount = particleCount * 6;

        // 精简顶点结构：省略冗余的 uv0（Shader 内直接由 positionOS.xy * 2 还原）与恒白 colors，显存与顶点带宽直降 46%
        var vertices = new Vector3[vCount];
        var uv1 = new Vector4[vCount];
        var indices = new int[iCount];

        float invCount = 1f / particleCount;
        Vector3 v0 = new Vector3(-0.5f, -0.5f, 0f);
        Vector3 v1 = new Vector3( 0.5f, -0.5f, 0f);
        Vector3 v2 = new Vector3( 0.5f,  0.5f, 0f);
        Vector3 v3 = new Vector3(-0.5f,  0.5f, 0f);

        for (int p = 0; p < particleCount; p++)
        {
            int b = p * 4;
            float s0 = Hash01(b + 0, randomSeed);
            float s1 = Hash01(b + 1, randomSeed);
            float s2 = Hash01(b + 2, randomSeed);
            float s3 = Hash01(b + 3, randomSeed);

            // 分层均匀相位（稳定无断流空白期）
            Vector4 seedVec = new Vector4((p + s0) * invCount, s1, s2, s3);

            vertices[b + 0] = v0;
            vertices[b + 1] = v1;
            vertices[b + 2] = v2;
            vertices[b + 3] = v3;

            uv1[b + 0] = seedVec;
            uv1[b + 1] = seedVec;
            uv1[b + 2] = seedVec;
            uv1[b + 3] = seedVec;

            int iBase = p * 6;
            indices[iBase + 0] = b + 0;
            indices[iBase + 1] = b + 2;
            indices[iBase + 2] = b + 1;
            indices[iBase + 3] = b + 0;
            indices[iBase + 4] = b + 3;
            indices[iBase + 5] = b + 2;
        }

        target.vertices = vertices;
        target.SetUVs(1, uv1);
        target.SetTriangles(indices, 0, calculateBounds: false);
        target.bounds = new Bounds(Vector3.zero, Vector3.one * boundsSize);

        return target;
    }

    private void AssignDefaultMaterialIfMissing()
    {
#if UNITY_EDITOR
        var mr = GetComponent<MeshRenderer>();
        if (mr != null && mr.sharedMaterial == null)
        {
            var mat = AssetDatabase.LoadAssetAtPath<Material>("Assets/0YZLibrary/Materials/BurstImplosionParticles.mat");
            if (mat != null)
            {
                mr.sharedMaterial = mat;
            }
        }
#endif
    }

    private static float Hash01(int n, int seed)
    {
        uint x = (uint)(n * 747796405 + seed * 2891336453 + 277803737);
        x = ((x >> (int)((x >> 28) + 4u)) ^ x) * 277803737u;
        x = (x >> 22) ^ x;
        return (x & 0x00FFFFFFu) * (1f / 16777216.0f);
    }

#if UNITY_EDITOR
    private static void ConfigureVfxRenderer(MeshRenderer mr, string matPath)
    {
        if (mr == null) return;
        mr.shadowCastingMode = ShadowCastingMode.Off;
        mr.receiveShadows = false;
        mr.lightProbeUsage = LightProbeUsage.Off;
        mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
        mr.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;

        var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
        if (mat != null)
        {
            mr.sharedMaterial = mat;
        }
    }

    [MenuItem("GameObject/Effects/Burst Implosion Particles (0YZLibrary)", false, 10)]
    private static void CreateBurstImplosionParticles(MenuCommand menuCommand)
    {
        var go = new GameObject("BurstImplosionParticles");
        GameObjectUtility.SetParentAndAlign(go, menuCommand.context as GameObject);
        go.AddComponent<BurstImplosionParticles>();
        ConfigureVfxRenderer(go.GetComponent<MeshRenderer>(), "Assets/0YZLibrary/Materials/BurstImplosionParticles.mat");
        Undo.RegisterCreatedObjectUndo(go, "Create Burst Implosion Particles");
        Selection.activeObject = go;
    }

    [MenuItem("GameObject/Effects/Burst Red Square Particles (0YZLibrary)", false, 11)]
    private static void CreateBurstRedSquareParticles(MenuCommand menuCommand)
    {
        var go = new GameObject("BurstRedSquareParticles");
        GameObjectUtility.SetParentAndAlign(go, menuCommand.context as GameObject);
        var comp = go.AddComponent<BurstImplosionParticles>();
        comp.particleCount = 120;
        comp.randomSeed = 4096;
        comp.EnsureMesh(force: true);
        ConfigureVfxRenderer(go.GetComponent<MeshRenderer>(), "Assets/0YZLibrary/Materials/BurstRedSquareParticles.mat");
        Undo.RegisterCreatedObjectUndo(go, "Create Burst Red Square Particles");
        Selection.activeObject = go;
    }

    [MenuItem("GameObject/Effects/Burst Energy Crackles (0YZLibrary)", false, 12)]
    private static void CreateBurstEnergyCrackles(MenuCommand menuCommand)
    {
        var go = new GameObject("BurstEnergyCrackles");
        GameObjectUtility.SetParentAndAlign(go, menuCommand.context as GameObject);
        var comp = go.AddComponent<BurstImplosionParticles>();
        comp.particleCount = 10;
        comp.randomSeed = 7777;
        comp.EnsureMesh(force: true);
        ConfigureVfxRenderer(go.GetComponent<MeshRenderer>(), "Assets/0YZLibrary/Materials/BurstEnergyCrackles.mat");
        Undo.RegisterCreatedObjectUndo(go, "Create Burst Energy Crackles");
        Selection.activeObject = go;
    }
#endif
}
