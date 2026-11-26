using System.Collections.Generic;
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

/// <summary>
/// 单 DrawCall 全 GPU 3D 透视螺旋汇入粒子网格生成器。
/// 挂载到爆发点空物体上即可（编辑模式与运行模式均实时生效，无需每帧 CPU 更新）。
/// </summary>
[ExecuteAlways]
[DisallowMultipleComponent]
[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
public sealed class BurstImplosionParticles : MonoBehaviour
{
    [Header("GPU Particle Mesh Settings")]
    [Tooltip("有限粒子总数（吸入中心后即消失，不再循环再生）")]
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
        EnsureMesh(force: false);
    }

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

        if (generatedMesh == null)
        {
            generatedMesh = new Mesh
            {
                name = "BurstImplosionParticles_GPUMesh",
                hideFlags = HideFlags.DontSave
            };
        }
        else
        {
            generatedMesh.Clear();
        }

        int vCount = particleCount * 4;
        int iCount = particleCount * 6;

        var vertices = new Vector3[vCount];
        var uv0 = new Vector2[vCount];
        var uv1 = new List<Vector4>(vCount);
        var colors = new Color[vCount];
        var indices = new int[iCount];

        // 使用确定性哈希生成均匀且自然的随机种子，并让角度分布带轻微星云束流聚集感
        for (int p = 0; p < particleCount; p++)
        {
            float s0 = Hash01(p * 4 + 0, randomSeed);
            float s1 = Hash01(p * 4 + 1, randomSeed);
            float s2 = Hash01(p * 4 + 2, randomSeed);
            float s3 = Hash01(p * 4 + 3, randomSeed);

            // 分层均匀相位（比纯随机更稳定，不会出现断流空白期）
            float phase = (p + s0) / particleCount;
            // 角度轻微偏重右侧与左下主旋臂，更贴合星铁镜头透视构图
            float angle01 = s1;
            Vector4 seedVec = new Vector4(phase, angle01, s2, s3);

            int vBase = p * 4;
            vertices[vBase + 0] = new Vector3(-0.5f, -0.5f, 0f);
            vertices[vBase + 1] = new Vector3( 0.5f, -0.5f, 0f);
            vertices[vBase + 2] = new Vector3( 0.5f,  0.5f, 0f);
            vertices[vBase + 3] = new Vector3(-0.5f,  0.5f, 0f);

            uv0[vBase + 0] = new Vector2(0f, 0f);
            uv0[vBase + 1] = new Vector2(1f, 0f);
            uv0[vBase + 2] = new Vector2(1f, 1f);
            uv0[vBase + 3] = new Vector2(0f, 1f);

            uv1.Add(seedVec);
            uv1.Add(seedVec);
            uv1.Add(seedVec);
            uv1.Add(seedVec);

            colors[vBase + 0] = Color.white;
            colors[vBase + 1] = Color.white;
            colors[vBase + 2] = Color.white;
            colors[vBase + 3] = Color.white;

            int iBase = p * 6;
            indices[iBase + 0] = vBase + 0;
            indices[iBase + 1] = vBase + 2;
            indices[iBase + 2] = vBase + 1;
            indices[iBase + 3] = vBase + 0;
            indices[iBase + 4] = vBase + 3;
            indices[iBase + 5] = vBase + 2;
        }

        generatedMesh.vertices = vertices;
        generatedMesh.uv = uv0;
        generatedMesh.SetUVs(1, uv1);
        generatedMesh.colors = colors;
        generatedMesh.triangles = indices;
        generatedMesh.bounds = new Bounds(Vector3.zero, Vector3.one * boundsSize);

        mf.sharedMesh = generatedMesh;

        builtCount = particleCount;
        builtSeed = randomSeed;
        builtBounds = boundsSize;
    }

    private void AssignDefaultMaterialIfMissing()
    {
#if UNITY_EDITOR
        var mr = GetComponent<MeshRenderer>();
        if (mr != null && mr.sharedMaterial == null)
        {
            var mat = AssetDatabase.LoadAssetAtPath<Material>("Assets/0YZLibrary/Mats/BurstImplosionParticles.mat");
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
        return (x & 0x00FFFFFFu) / 16777216.0f;
    }

#if UNITY_EDITOR
    [MenuItem("GameObject/Effects/Burst Implosion Particles (0YZLibrary)", false, 10)]
    private static void CreateBurstImplosionParticles(MenuCommand menuCommand)
    {
        var go = new GameObject("BurstImplosionParticles");
        GameObjectUtility.SetParentAndAlign(go, menuCommand.context as GameObject);
        go.AddComponent<BurstImplosionParticles>();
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

        var mr = go.GetComponent<MeshRenderer>();
        var mat = AssetDatabase.LoadAssetAtPath<Material>("Assets/0YZLibrary/Mats/BurstRedSquareParticles.mat");
        if (mr != null && mat != null)
        {
            mr.sharedMaterial = mat;
        }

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

        var mr = go.GetComponent<MeshRenderer>();
        var mat = AssetDatabase.LoadAssetAtPath<Material>("Assets/0YZLibrary/Mats/BurstEnergyCrackles.mat");
        if (mr != null && mat != null)
        {
            mr.sharedMaterial = mat;
        }

        Undo.RegisterCreatedObjectUndo(go, "Create Burst Energy Crackles");
        Selection.activeObject = go;
    }
#endif
}
