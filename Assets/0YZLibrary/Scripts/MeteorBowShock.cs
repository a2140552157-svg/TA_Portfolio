using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;
#endif

/// <summary>
/// 陨石头部脱体激波气浪（量产就绪：全局静态共享 LOD 网格池 + GPU Instancing 合批 + 四级距离 LOD）：
/// - 同构型多颗陨石全局共享同一套 LOD 0 / LOD 1 / LOD 2 网格（0 份冗余显存，按引用计数自动回收）；
/// - 配合 Shader GPU Instancing，场景放 1 颗或 50 颗自动按 LOD 合批为 1~3 个 Instanced Draw Call；
/// - 视锥外自动休眠；支持 Inspector 一键强制预览任意 LOD 级别。
/// </summary>
[ExecuteAlways]
[DisallowMultipleComponent]
[RequireComponent(typeof(MeshFilter), typeof(MeshRenderer))]
public sealed class MeteorBowShock : MonoBehaviour
{
    [Header("气动激波罩轮廓（局部 -Z 为迎风鼻尖，+Z 为拖尾方向）")]
    [Range(0.2f, 4.5f)] public float noseStandoff = 1.65f;
    [Range(1.5f, 18f)] public float shellLength = 7.6f;
    [Range(0.5f, 8f)] public float outerRadius = 2.65f;
    [Range(0.25f, 0.85f)] public float noseBluntness = 0.44f;
    [Range(0f, 0.8f)] public float tailFlare = 0.24f;
    public bool includeOuterShockFront = true;

    [Header("LOD 0 基准网格精度（LOD 1/2 自动按级瘦身）")]
    [Range(16, 48)] public int radialSegments = 32;
    [Range(8, 32)] public int axialSegments = 16;

    [Header("多级距离 LOD（网格 + Overdraw 层数 + Shader 带宽同步降级）")]
    public bool enableLod = true;
    [Range(5f, 2000f)] public float lod1Distance = 35f;
    [Range(10f, 2000f)] public float lod2Distance = 70f;
    [Range(0f, 2000f)] public float cullDistance = 160f;
    [Range(-1, 2)] public int forceLodPreview = -1;
    internal Vector4 rainTint = Vector4.one;
    internal float impactFade = 1f, editDynamicStrength = -1f;
    private float lastUploadedImpactFade = 1f;
    private static readonly int IdImpactFade = Shader.PropertyToID("_ImpactFade");
    internal bool detailedMidRain; // 第二镜中景保留 LOD1 网格，单独开启火焰扰动

    [Header("联动父级 YHSmoke 浓烟粒子统一距离 LOD")]
    [Tooltip("勾选：父级 YHSmoke 浓烟粒子严格按本组件的真实相机距离 LOD 同步调节发射率与远距剔除（全部实例一视同仁，保存场景自动无损归位）")]
    public bool syncParentSmokeLod = true;
    [Range(0.1f, 1f)] public float smokeLod1EmissionScale = 0.55f;
    [Range(0.05f, 1f)] public float smokeLod2EmissionScale = 0.25f;

    [Header("下落速度动态联动（自动匹配 YHSmokeFallUI）")]
    public bool respondToFallSpeed = true;
    [Range(5f, 80f)] public float referenceFallSpeed = 30f;
    [Range(0f, 1.5f)] public float idleStrength = 0.68f;
    [Range(0.5f, 2.5f)] public float maxSpeedStrength = 1.48f;
    [Range(1f, 20f)] public float speedSmooth = 7.5f;

    private static readonly int IdFlowSpeed = Shader.PropertyToID("_FlowSpeed");
    private static readonly int IdFlowPhase = Shader.PropertyToID("_FlowPhase");
    private static readonly int IdUseExternalPhase = Shader.PropertyToID("_UseExternalPhase");
    private static readonly int IdDynamicStrength = Shader.PropertyToID("_DynamicStrength");
    private static readonly int IdDynamicStretch = Shader.PropertyToID("_DynamicStretch");
    private static readonly int IdRainTint = Shader.PropertyToID("_RainTint");
    private static readonly int IdLodParams = Shader.PropertyToID("_LodParams");

    private const float TeleportGuardSqr = 15f * 15f;
    private const float LodHysteresis = 2.5f;

    // 全局静态共享 LOD 网格池：同参数多颗陨石共享同一组 Mesh，实现零冗余显存 + GPU Instancing 合批
    private readonly struct MeshKey : IEquatable<MeshKey>
    {
        public readonly int standoff, length, radius, blunt, flare, radSeg, axSeg;
        public readonly bool outerFront;

        public MeshKey(MeteorBowShock s)
        {
            standoff = Mathf.RoundToInt(s.noseStandoff * 1000f);
            length = Mathf.RoundToInt(s.shellLength * 1000f);
            radius = Mathf.RoundToInt(s.outerRadius * 1000f);
            blunt = Mathf.RoundToInt(s.noseBluntness * 1000f);
            flare = Mathf.RoundToInt(s.tailFlare * 1000f);
            radSeg = s.radialSegments;
            axSeg = s.axialSegments;
            outerFront = s.includeOuterShockFront;
        }

        public bool Equals(MeshKey o) =>
            standoff == o.standoff && length == o.length && radius == o.radius &&
            blunt == o.blunt && flare == o.flare && radSeg == o.radSeg &&
            axSeg == o.axSeg && outerFront == o.outerFront;

        public override bool Equals(object obj) => obj is MeshKey k && Equals(k);
        public override int GetHashCode()
        {
            unchecked
            {
                int h = 17;
                h = h * 31 + standoff; h = h * 31 + length; h = h * 31 + radius;
                h = h * 31 + blunt; h = h * 31 + flare; h = h * 31 + radSeg;
                h = h * 31 + axSeg; h = h * 31 + (outerFront ? 1 : 0);
                return h;
            }
        }
    }

    private sealed class SharedLodSet
    {
        public Mesh lod0, lod1, lod2;
        public int refCount;
        public Mesh Get(int lod) => lod == 0 ? lod0 : (lod == 1 ? lod1 : lod2);
        public void DestroyAll()
        {
            DestroyMesh(ref lod0); DestroyMesh(ref lod1); DestroyMesh(ref lod2);
        }
        private static void DestroyMesh(ref Mesh m)
        {
            if (m == null) return;
            if (Application.isPlaying) Destroy(m); else DestroyImmediate(m);
            m = null;
        }
    }

    private static readonly Dictionary<MeshKey, SharedLodSet> SharedPool = new Dictionary<MeshKey, SharedLodSet>();

    public int CurrentLodLevel => currentLod;
    public float CurrentCameraDistance => lastCameraDistance;
    public int CurrentVertexCount => (currentLod < 3 && activeSet?.Get(currentLod) != null) ? activeSet.Get(currentLod).vertexCount : 0;
    public int CurrentTriangleCount => (currentLod < 3 && activeSet?.Get(currentLod) != null) ? (int)(activeSet.Get(currentLod).GetIndexCount(0) / 3) : 0;

    internal void SetImpactFade(float value)
    {
        impactFade = value;
        if (meshRenderer == null || Mathf.Approximately(value,lastUploadedImpactFade)) return;
        mpb ??= new MaterialPropertyBlock();
        meshRenderer.GetPropertyBlock(mpb);
        WriteImpactFade(mpb, value);
        meshRenderer.SetPropertyBlock(mpb);
    }

    // 背景雨与流动相位共用同一次属性块提交。
    internal void WriteImpactFade(MaterialPropertyBlock block, float value)
    {
        impactFade = value;
        block.SetFloat(IdImpactFade, value);
        lastUploadedImpactFade = value;
        propertyBlockActive = true;
    }

    public void RefreshLodNow()
    {
        lastUploadedLodParams = new Vector4(-999f, -999f, -999f, -999f);
        UpdateLodSelectionAndParams(forceSync: true);
    }

    private MeshFilter meshFilter;
    private MeshRenderer meshRenderer;
    private MeshKey activeKey;
    private SharedLodSet activeSet;
    private bool hasAcquiredSet;
    private MaterialPropertyBlock mpb;

    private Material cachedMaterial;
    private bool cachedHasFlowSpeed;
    private bool meshDirty = true;
    private bool propertyBlockActive;
    private bool isVisible = true;
    private bool culledByDistance;
    private int currentLod = -1;
    private float lastCameraDistance;
    private Vector4 lastUploadedLodParams = new Vector4(-999f, -999f, -999f, -999f);

    // 父级 YHSmoke 浓烟粒子统一距离 LOD 缓存与无损恢复快照
    private ParticleSystem parentSmokePS;
    private ParticleSystemRenderer parentSmokePSR;
    private bool hasSavedParentSmoke;
    private float savedSmokeRateOverTime = 1f;
    private float savedSmokeRateOverDist = 1f;
    private bool savedSmokeRendererEnabled = true;
    private int lastAppliedSmokeLod = -1;

    internal bool useRainPathSpeed;
    private Vector3 MotionPosition => useRainPathSpeed ? transform.localPosition : transform.position; // 中景按原轨迹测速度，排除相机跟随和缩放
    private Vector3 prevWorldPos;
    private bool hasPrevPos;
    private float smoothedSpeed;
    private float flowPhase;

    private void OnEnable()
    {
        EnsureComponents();
        ConfigureRenderer();
        AcquireOrRefreshSharedMeshes();
        prevWorldPos = MotionPosition;
        hasPrevPos = true;
        smoothedSpeed = 0f;
        isVisible = true;
        culledByDistance = false;
        currentLod = -1;
        lastUploadedLodParams = new Vector4(-999f, -999f, -999f, -999f);
        UpdateLodSelectionAndParams(forceSync: true);
#if UNITY_EDITOR
        SceneView.duringSceneGui -= OnSceneGuiUpdate;
        SceneView.duringSceneGui += OnSceneGuiUpdate;
        EditorSceneManager.sceneSaving -= OnSceneSaving;
        EditorSceneManager.sceneSaving += OnSceneSaving;
        EditorSceneManager.sceneSaved -= OnSceneSaved;
        EditorSceneManager.sceneSaved += OnSceneSaved;
#endif
    }

    private void OnDisable()
    {
#if UNITY_EDITOR
        SceneView.duringSceneGui -= OnSceneGuiUpdate;
        EditorSceneManager.sceneSaving -= OnSceneSaving;
        EditorSceneManager.sceneSaved -= OnSceneSaved;
#endif
        RestoreParentSmokeLod();
        ReleaseSharedMeshes();
    }

    private void OnDestroy()
    {
#if UNITY_EDITOR
        SceneView.duringSceneGui -= OnSceneGuiUpdate;
        EditorSceneManager.sceneSaving -= OnSceneSaving;
        EditorSceneManager.sceneSaved -= OnSceneSaved;
#endif
        RestoreParentSmokeLod();
        ReleaseSharedMeshes();
    }

#if UNITY_EDITOR
    private bool reApplySmokeLodAfterSave;

    private void OnSceneSaving(Scene scene, string path)
    {
        reApplySmokeLodAfterSave = hasSavedParentSmoke;
        RestoreParentSmokeLod();
    }

    private void OnSceneSaved(Scene scene)
    {
        if (reApplySmokeLodAfterSave && this != null && isActiveAndEnabled)
        {
            reApplySmokeLodAfterSave = false;
            ApplyParentSmokeLod(currentLod, force: true);
        }
    }

    private void OnSceneGuiUpdate(SceneView sv)
    {
        if (!Application.isPlaying && this != null && isActiveAndEnabled)
        {
            UpdateLodSelectionAndParams(forceSync: false);
        }
    }
#endif

    private void OnValidate()
    {
        noseStandoff = Mathf.Clamp(noseStandoff, 0.2f, 4.5f);
        shellLength = Mathf.Clamp(shellLength, 1.5f, 18f);
        outerRadius = Mathf.Clamp(outerRadius, 0.5f, 8f);
        noseBluntness = Mathf.Clamp(noseBluntness, 0.25f, 0.85f);
        tailFlare = Mathf.Clamp(tailFlare, 0f, 0.8f);
        radialSegments = Mathf.Clamp(radialSegments, 16, 48);
        axialSegments = Mathf.Clamp(axialSegments, 8, 32);
        lod1Distance = Mathf.Clamp(lod1Distance, 5f, 1995f);
        lod2Distance = Mathf.Clamp(Mathf.Max(lod2Distance, lod1Distance + 5f), 10f, 2000f);
        cullDistance = cullDistance > 0.01f ? Mathf.Clamp(Mathf.Max(cullDistance, lod2Distance + 10f), 20f, 2000f) : 0f;
        forceLodPreview = Mathf.Clamp(forceLodPreview, -1, 2);
        smokeLod1EmissionScale = Mathf.Clamp(smokeLod1EmissionScale, 0.1f, 1f);
        smokeLod2EmissionScale = Mathf.Clamp(smokeLod2EmissionScale, 0.05f, 1f);
        referenceFallSpeed = Mathf.Max(referenceFallSpeed, 1f);
        meshDirty = true;
        lastAppliedSmokeLod = -1;
        lastUploadedLodParams = new Vector4(-999f, -999f, -999f, -999f);
    }

    public void RestoreParentSmokeLod()
    {
        if (!hasSavedParentSmoke) return;
        if (parentSmokePS != null)
        {
            var em = parentSmokePS.emission;
            em.rateOverTimeMultiplier = savedSmokeRateOverTime;
            em.rateOverDistanceMultiplier = savedSmokeRateOverDist;
        }
        if (parentSmokePSR != null)
        {
            parentSmokePSR.enabled = savedSmokeRendererEnabled;
        }
        hasSavedParentSmoke = false;
        lastAppliedSmokeLod = -1;
    }

    private void ApplyParentSmokeLod(int lodTier, bool force)
    {
        if (!syncParentSmokeLod || !enableLod)
        {
            RestoreParentSmokeLod();
            return;
        }

        Transform parentTf = transform.parent;
        if (parentTf == null) return;

        if (parentSmokePS == null || parentSmokePS.transform != parentTf)
        {
            RestoreParentSmokeLod();
            parentSmokePS = parentTf.GetComponent<ParticleSystem>();
            parentSmokePSR = parentSmokePS != null ? parentTf.GetComponent<ParticleSystemRenderer>() : null;
        }
        if (parentSmokePS == null) return;

        if (!hasSavedParentSmoke)
        {
            var emSnap = parentSmokePS.emission;
            savedSmokeRateOverTime = emSnap.rateOverTimeMultiplier;
            savedSmokeRateOverDist = emSnap.rateOverDistanceMultiplier;
            savedSmokeRendererEnabled = parentSmokePSR == null || parentSmokePSR.enabled;
            hasSavedParentSmoke = true;
        }

        if (!force && lodTier == lastAppliedSmokeLod) return;
        lastAppliedSmokeLod = lodTier;

        float mul;
        switch (lodTier)
        {
            case 0: mul = 1.0f; break;
            case 1: mul = smokeLod1EmissionScale; break;
            case 2: mul = smokeLod2EmissionScale; break;
            default: mul = 0.0f; break;
        }

        var em = parentSmokePS.emission;
        em.rateOverTimeMultiplier = savedSmokeRateOverTime * mul;
        em.rateOverDistanceMultiplier = savedSmokeRateOverDist * mul;
        if (parentSmokePSR != null)
        {
            parentSmokePSR.enabled = savedSmokeRendererEnabled && lodTier < 3;
        }
    }

    private void OnBecameVisible()
    {
        isVisible = true;
        prevWorldPos = MotionPosition;
        hasPrevPos = true;
    }

    private void OnBecameInvisible() => isVisible = false;

    private void Update()
    {
        if (meshDirty || activeSet == null || activeSet.lod0 == null)
        {
            EnsureComponents();
            AcquireOrRefreshSharedMeshes();
            currentLod = -1;
        }

        UpdateLodSelectionAndParams(forceSync: false);
        if (culledByDistance || !Application.isPlaying || !isVisible || !respondToFallSpeed) return;

        float dt = Time.deltaTime;
        if (dt <= 0.00001f) return;

        Vector3 curPos = MotionPosition;
        float instSpeed = 0f;
        if (hasPrevPos)
        {
            float sqrDist = (curPos - prevWorldPos).sqrMagnitude;
            if (sqrDist > 1e-8f && sqrDist < TeleportGuardSqr) instSpeed = Mathf.Sqrt(sqrDist) / dt;
        }
        prevWorldPos = curPos;
        hasPrevPos = true;

        smoothedSpeed = Mathf.Lerp(smoothedSpeed, instSpeed, 1f - Mathf.Exp(-speedSmooth * dt));

        float baseFlow = ReadBaseFlowSpeed();
        float speedRatio = Mathf.Clamp01(smoothedSpeed / referenceFallSpeed);
        float dynStrength = Mathf.Lerp(idleStrength, maxSpeedStrength, speedRatio);
        float dynStretch = Mathf.Lerp(0.88f, 1.32f, speedRatio);
        flowPhase = Mathf.Repeat(flowPhase + baseFlow * Mathf.Lerp(0.62f, 1.85f, speedRatio) * dt, 1000f);

        if (mpb == null) mpb = new MaterialPropertyBlock();
        mpb.SetFloat(IdUseExternalPhase, 1f);
        mpb.SetFloat(IdFlowPhase, flowPhase);
        mpb.SetFloat(IdDynamicStrength, dynStrength);
        mpb.SetFloat(IdImpactFade,impactFade);
        lastUploadedImpactFade = impactFade;
        mpb.SetFloat(IdDynamicStretch, dynStretch);
        mpb.SetVector(IdLodParams, ComputeLodParamsVector());
        mpb.SetVector(IdRainTint, rainTint);
        meshRenderer.SetPropertyBlock(mpb);
        propertyBlockActive = true;
    }

    private void AcquireOrRefreshSharedMeshes()
    {
        meshDirty = false;
        MeshKey key = new MeshKey(this);
        if (hasAcquiredSet && activeKey.Equals(key) && activeSet != null && activeSet.lod0 != null) return;

        ReleaseSharedMeshes();
        if (!SharedPool.TryGetValue(key, out SharedLodSet set) || set.lod0 == null)
        {
            set = new SharedLodSet
            {
                lod0 = BuildSingleLodMesh("MeteorBowShock_SharedLOD0", radialSegments, axialSegments, true, true, includeOuterShockFront),
                lod1 = BuildSingleLodMesh("MeteorBowShock_SharedLOD1", Mathf.Max(14, radialSegments * 9 / 16), Mathf.Max(8, axialSegments * 5 / 8), false, false, includeOuterShockFront),
                lod2 = BuildSingleLodMesh("MeteorBowShock_SharedLOD2", Mathf.Max(10, radialSegments * 3 / 8), Mathf.Max(6, axialSegments * 3 / 8), false, false, false),
                refCount = 0
            };
            SharedPool[key] = set;
        }

        set.refCount++;
        activeKey = key;
        activeSet = set;
        hasAcquiredSet = true;
    }

    private void ReleaseSharedMeshes()
    {
        if (!hasAcquiredSet) return;
        hasAcquiredSet = false;
        if (activeSet != null)
        {
            activeSet.refCount--;
            if (activeSet.refCount <= 0)
            {
                SharedPool.Remove(activeKey);
                activeSet.DestroyAll();
            }
            activeSet = null;
        }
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

    private Vector4 ComputeLodParamsVector()
    {
        float shaderLod = !enableLod || (detailedMidRain && forceLodPreview == 1) ? 0f : forceLodPreview;
        return new Vector4(lod1Distance,lod2Distance,cullDistance,shaderLod);
    }

    private float ResolveActiveCameraDistance()
    {
        Vector3 selfPos = transform.position;
        float bestSqr = float.MaxValue;

        if (Application.isPlaying)
        {
            Camera mainCam = Camera.main;
            if (mainCam != null) bestSqr = (mainCam.transform.position - selfPos).sqrMagnitude;
        }
        else
        {
#if UNITY_EDITOR
            SceneView sv = SceneView.lastActiveSceneView;
            if (sv != null && sv.camera != null) bestSqr = (sv.camera.transform.position - selfPos).sqrMagnitude;
#endif
            Camera mainCam = Camera.main;
            if (mainCam != null)
            {
                float mainSqr = (mainCam.transform.position - selfPos).sqrMagnitude;
                if (mainSqr < bestSqr) bestSqr = mainSqr;
            }
        }
        return bestSqr < float.MaxValue * 0.5f ? Mathf.Sqrt(bestSqr) : 0f;
    }

    private void UpdateLodSelectionAndParams(bool forceSync)
    {
        EnsureComponents();
        lastCameraDistance = ResolveActiveCameraDistance();

        int targetLod;
        bool shouldCull = false;

        if (!enableLod) targetLod = 0;
        else if (forceLodPreview >= 0) targetLod = forceLodPreview;
        else
        {
            bool hasCull = cullDistance > lod2Distance + 5f;
            shouldCull = hasCull && lastCameraDistance >= (culledByDistance ? cullDistance - LodHysteresis : cullDistance + LodHysteresis);
            if (shouldCull) targetLod = 3;
            else
            {
                float d1Exit = Mathf.Max(lod1Distance - LodHysteresis, 1f);
                float d2Exit = Mathf.Max(lod2Distance - LodHysteresis, lod1Distance + 1f);
                targetLod = currentLod == 2 ? (lastCameraDistance < d2Exit ? (lastCameraDistance < d1Exit ? 0 : 1) : 2)
                          : currentLod == 1 ? (lastCameraDistance >= lod2Distance ? 2 : (lastCameraDistance < d1Exit ? 0 : 1))
                          : (lastCameraDistance >= lod2Distance ? 2 : (lastCameraDistance >= lod1Distance ? 1 : 0));
            }
        }

        if (shouldCull != culledByDistance || forceSync)
        {
            culledByDistance = shouldCull;
            if (meshRenderer != null) meshRenderer.enabled = !culledByDistance;
        }

        if (targetLod != currentLod || forceSync)
        {
            currentLod = targetLod;
            if (currentLod < 3 && activeSet != null)
            {
                Mesh targetMesh = activeSet.Get(currentLod);
                if (targetMesh != null && meshFilter.sharedMesh != targetMesh) meshFilter.sharedMesh = targetMesh;
            }
        }

        ApplyParentSmokeLod(currentLod, forceSync);

        Vector4 lodParams = ComputeLodParamsVector();
        bool isDefault = Mathf.Approximately(impactFade,1f) && editDynamicStrength < 0f && Mathf.Approximately(lodParams.x, 35f) && Mathf.Approximately(lodParams.y, 70f)
                      && Mathf.Approximately(lodParams.z, 160f) && Mathf.Approximately(lodParams.w, -1f);

        if (!Application.isPlaying || !respondToFallSpeed)
        {
            if (isDefault)
            {
                if (propertyBlockActive || forceSync)
                {
                    meshRenderer.SetPropertyBlock(null);
                    lastUploadedImpactFade = 1f;
                    propertyBlockActive = false;
                    lastUploadedLodParams = lodParams;
                }
            }
            else if (forceSync || lodParams != lastUploadedLodParams || !Mathf.Approximately(impactFade,lastUploadedImpactFade))
            {
                if (mpb == null) mpb = new MaterialPropertyBlock();
                mpb.Clear();
                mpb.SetFloat(IdImpactFade,impactFade);
                lastUploadedImpactFade = impactFade;
                if (!Application.isPlaying && editDynamicStrength >= 0f) mpb.SetFloat(IdDynamicStrength,editDynamicStrength);
                mpb.SetVector(IdLodParams, lodParams);
                mpb.SetVector(IdRainTint, rainTint);
                meshRenderer.SetPropertyBlock(mpb);
                propertyBlockActive = true;
                lastUploadedLodParams = lodParams;
            }
        }
    }

    private float ReadBaseFlowSpeed()
    {
        Material sharedMat = meshRenderer.sharedMaterial;
        if (sharedMat != cachedMaterial)
        {
            cachedMaterial = sharedMat;
            cachedHasFlowSpeed = sharedMat != null && sharedMat.HasProperty(IdFlowSpeed);
        }
        return cachedHasFlowSpeed ? sharedMat.GetFloat(IdFlowSpeed) : 2.65f;
    }

    private Mesh BuildSingleLodMesh(string meshName, int mainRad, int mainAx, bool withBackWall, bool withInnerSheath, bool withOuterFront)
    {
        int innerRad = Mathf.Max(12, (mainRad * 3) / 4), innerAx = Mathf.Max(6, (mainAx * 3) / 4);
        int frontRad = Mathf.Max(14, (mainRad * 7) / 8), frontAx = Mathf.Max(6, (mainAx * 5) / 8);

        int mainVerts = (mainRad + 1) * (mainAx + 1);
        int totalVerts = mainVerts * (withBackWall ? 2 : 1) + (withInnerSheath ? (innerRad + 1) * (innerAx + 1) : 0) + (withOuterFront ? (frontRad + 1) * (frontAx + 1) : 0);
        int mainIdx = mainRad * (mainAx * 2 - 1) * 3;
        int totalIndices = mainIdx * (withBackWall ? 2 : 1) + (withInnerSheath ? innerRad * (innerAx * 2 - 1) * 3 : 0) + (withOuterFront ? frontRad * (frontAx * 2 - 1) * 3 : 0);

        Vector3[] verts = new Vector3[totalVerts], norms = new Vector3[totalVerts];
        Vector2[] uvs = new Vector2[totalVerts];
        Color32[] cols = new Color32[totalVerts];
        int[] indices = new int[totalIndices];
        int vCur = 0, iCur = 0;

        if (withBackWall) AppendShell(verts, norms, uvs, cols, indices, ref vCur, ref iCur, mainRad, mainAx, -noseStandoff, shellLength, outerRadius, noseBluntness, tailFlare, 0.5f, 1.0f, true);
        if (withInnerSheath) AppendShell(verts, norms, uvs, cols, indices, ref vCur, ref iCur, innerRad, innerAx, -noseStandoff * 0.72f, shellLength * 0.68f, outerRadius * 0.68f, noseBluntness * 0.96f, tailFlare * 0.75f, 0.0f, 0.85f, false);
        AppendShell(verts, norms, uvs, cols, indices, ref vCur, ref iCur, mainRad, mainAx, -noseStandoff, shellLength, outerRadius, noseBluntness, tailFlare, 0.5f, 1.0f, false);
        if (withOuterFront) AppendShell(verts, norms, uvs, cols, indices, ref vCur, ref iCur, frontRad, frontAx, -noseStandoff * 1.18f, shellLength * 0.46f, outerRadius * 1.14f, noseBluntness * 0.88f, tailFlare * 1.15f, 1.0f, 0.68f, false);

        Mesh mesh = new Mesh { name = meshName, hideFlags = HideFlags.DontSaveInEditor | HideFlags.DontSaveInBuild };
        mesh.vertices = verts; mesh.normals = norms; mesh.uv = uvs; mesh.colors32 = cols; mesh.triangles = indices;
        mesh.RecalculateBounds();
        Bounds b = mesh.bounds;
        b.Expand(new Vector3(1.5f, 1.5f, shellLength * 0.45f));
        mesh.bounds = b;
        mesh.UploadMeshData(true); // 静态只读上传，直接释放 CPU 端网格内存副本！
        return mesh;
    }

    private static void AppendShell(
        Vector3[] vertices, Vector3[] normals, Vector2[] uvs, Color32[] colors, int[] indices,
        ref int vOffset, ref int iOffset, int radSegs, int axSegs,
        float noseZ, float length, float maxRad, float exponent, float flare, float shellId, float layerWeight, bool isBackWall)
    {
        int cols = radSegs + 1, rows = axSegs + 1;
        float invFlareNorm = 1f / (1f + flare), totalArc = 0f;
        float[] ringR = new float[rows], ringZ = new float[rows], ringT = new float[rows], ringArc = new float[rows], ringNr = new float[rows], ringNz = new float[rows];

        for (int j = 0; j < rows; j++)
        {
            float t = Mathf.Pow((float)j / axSegs, 1.38f);
            ringT[j] = t;
            float r = t <= 1e-5f ? 0.0001f : maxRad * (Mathf.Pow(t, exponent) + flare * t * t) * invFlareNorm;
            float z = noseZ + length * t;
            ringR[j] = r; ringZ[j] = z;
            if (j > 0) totalArc += Mathf.Sqrt((r - ringR[j - 1]) * (r - ringR[j - 1]) + (z - ringZ[j - 1]) * (z - ringZ[j - 1]));
            ringArc[j] = totalArc;
            if (t <= 1e-4f) { ringNr[j] = 0f; ringNz[j] = -1f; }
            else
            {
                float drdt = maxRad * (exponent * Mathf.Pow(t, exponent - 1f) + 2f * flare * t) * invFlareNorm;
                float invL = 1f / Mathf.Sqrt(length * length + drdt * drdt);
                ringNr[j] = length * invL; ringNz[j] = -drdt * invL;
            }
        }

        float invTotalArc = totalArc > 1e-5f ? 1f / totalArc : 1f;
        int baseVert = vOffset;
        byte shellByte = (byte)Mathf.RoundToInt(Mathf.Clamp01(shellId) * 255f);
        byte weightByte = (byte)Mathf.RoundToInt(Mathf.Clamp01(layerWeight) * 255f);
        byte frontByte = isBackWall ? (byte)0 : (byte)255;

        for (int j = 0; j < rows; j++)
        {
            float r = ringR[j], z = ringZ[j], nr = ringNr[j], nz = ringNz[j], arcV = ringArc[j] * invTotalArc;
            Color32 c = new Color32(shellByte, (byte)Mathf.RoundToInt(Mathf.Clamp01(ringT[j]) * 255f), weightByte, frontByte);
            for (int i = 0; i < cols; i++)
            {
                float u = (float)i / radSegs, angle = u * Mathf.PI * 2f, ca = Mathf.Cos(angle), sa = Mathf.Sin(angle);
                vertices[vOffset] = new Vector3(r * ca, r * sa, z);
                normals[vOffset] = new Vector3(nr * ca, nr * sa, nz);
                uvs[vOffset] = new Vector2(u, arcV);
                colors[vOffset] = c;
                vOffset++;
            }
        }

        for (int j = 0; j < axSegs; j++)
        {
            int rowA = baseVert + j * cols, rowB = rowA + cols;
            bool apex = j == 0;
            for (int i = 0; i < radSegs; i++)
            {
                int v00 = rowA + i, v10 = v00 + 1, v01 = rowB + i, v11 = v01 + 1;
                if (isBackWall)
                {
                    if (!apex) { indices[iOffset++] = v00; indices[iOffset++] = v01; indices[iOffset++] = v10; }
                    indices[iOffset++] = v10; indices[iOffset++] = v01; indices[iOffset++] = v11;
                }
                else
                {
                    if (!apex) { indices[iOffset++] = v00; indices[iOffset++] = v10; indices[iOffset++] = v01; }
                    indices[iOffset++] = v10; indices[iOffset++] = v11; indices[iOffset++] = v01;
                }
            }
        }
    }
}
