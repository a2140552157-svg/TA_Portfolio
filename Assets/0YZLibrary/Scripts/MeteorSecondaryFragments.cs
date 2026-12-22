using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
#if UNITY_EDITOR
using UnityEditor;
#endif

/// <summary>
/// 陨石次生小火球 + 波浪烟火拖尾 + 焦黑碎岩火星（量产级原生 C++ ParticleSystem 驱动）：
/// - 0 行每帧动态网格拼装代码，运动、波浪扰动、丝带拖尾全部交由 Unity C++ SIMD Shuriken 引擎计算；
/// - 严格收紧 Max Particles（火球上限 24、碎岩上限 48），直接支持未来同屏 30~50 颗陨石扩展；
/// - 自动同步同级 MeteorBowShock 四级距离 LOD：中景减半发射、远景关停碎岩省 1 Draw Call 并切零贴图着色、超远停发零开销。
/// </summary>
[ExecuteAlways]
[DisallowMultipleComponent]
public sealed class MeteorSecondaryFragments : MonoBehaviour
{
    [Header("材质引用（0 新增贴图）")]
    public Material fireballMaterial;
    public Material trailMaterial;
    public Material debrisMaterial;

    [Header("次生小火球与剥离分布（原生 C++ ParticleSystem）")]
    [Tooltip("目标活跃火球规模（自动换算为发射率，MaxParticles 收紧防内存浪费）")]
    [Range(4, 32)] public int fireballCount = 14;
    [Range(0.5f, 12f)] public float spawnRadiusMin = 2.4f;
    [Range(1f, 16f)] public float spawnRadiusMax = 5.2f;
    [Range(0.5f, 14f)] public float spawnAxialSpread = 5.5f;
    [Range(0.2f, 3f)] public float fireballSizeMin = 0.65f;
    [Range(0.3f, 5f)] public float fireballSizeMax = 1.55f;
    [Range(1.2f, 4.5f)] public float fireballStretch = 2.35f;

    [Header("波浪烟火拖尾（内置 Trails 模块）")]
    [Tooltip("拖尾网格细腻度（数值越大节点越密，LOD 1/2 自动稀疏减面）")]
    [Range(6, 20)] public int trailSegments = 14;
    [Range(0.3f, 2.0f)] public float trailWidthScale = 0.85f;
    [Tooltip("拖尾存活时长参考（配合下落速度决定拖尾长度）")]
    [Range(6f, 60f)] public float previewWindSpeed = 26f;
    [Tooltip("下落时继承主陨石速度比例（<1 形成真实气动滞后剥离，自然向下飞行并向上拉尾）")]
    [Range(0.15f, 0.95f)] public float inheritFallRatio = 0.68f;
    [Tooltip("C++ Simplex 涡旋扰动强度（让拖尾自动走出自然波浪弧线）")]
    [Range(0f, 8f)] public float turbulenceWeave = 2.4f;
    [Range(0.6f, 4.5f)] public float fragmentLifetime = 1.85f;

    [Header("焦黑碎岩渣 & 飞溅火星（独立轻量 ParticleSystem）")]
    public bool enableDebrisAndSparks = true;
    [Range(8, 80)] public int debrisCount = 40;
    [Range(0.1f, 2f)] public float debrisSizeScale = 0.62f;
    [Range(0f, 1f)] public float sparkRatio = 0.38f;

    [Header("四级距离 LOD（自动同步同级 MeteorBowShock）")]
    public bool syncLodWithBowShock = true;
    public bool enableLod = true;
    [Range(5f, 2000f)] public float lod1Distance = 150f;
    [Range(10f, 2000f)] public float lod2Distance = 230f;
    [Range(0f, 2000f)] public float cullDistance = 350f;
    [Range(-1, 2)] public int forceLodPreview = -1;

    [HideInInspector] public bool animateInEditMode = true;

    private static readonly int IdLodTier = Shader.PropertyToID("_LodTier");
    private static readonly List<ParticleSystemVertexStream> ParticleStreams = new List<ParticleSystemVertexStream>
    {
        ParticleSystemVertexStream.Position,
        ParticleSystemVertexStream.Color,
        ParticleSystemVertexStream.UV,
        ParticleSystemVertexStream.StableRandomX
    };

    private const float LodHysteresis = 2.5f;

    public int CurrentLodLevel => currentLod;
    public float CurrentCameraDistance => lastCamDistance;
    public int ActiveFireballCount => fireballPS != null ? fireballPS.particleCount : 0;
    public int ActiveDebrisCount => debrisPS != null ? debrisPS.particleCount : 0;
    public int ActiveDrawCalls =>
        currentLod >= 3 ? 0 :
        ((fireballPSR != null && fireballPSR.enabled ? (poolFireballs ? 1 : 2) : 0) + (debrisPSR != null && debrisPSR.enabled ? 1 : 0));

    private ParticleSystem fireballPS, debrisPS;
    private ParticleSystemRenderer fireballPSR, debrisPSR;
    private GameObject fireballObj, debrisObj;
    private MaterialPropertyBlock mpb;
    private MeteorBowShock siblingBowShock;

    private int currentLod = -1;
    private float lastCamDistance;
    private bool culledByDistance;
    internal bool poolFireballs;
    internal ParticleSystem RainFireballs => poolFireballs && fireballPSR != null && fireballPSR.enabled ? fireballPS : null;
    internal bool followRainParent; // 仅第二镜近景克隆启用
    internal float rainLife = 0.65f, rainSpeed = 1f, rainNoise = 1f, rainTrail = 0.35f;
    private bool configDirty = true;

    private void OnEnable()
    {
        EnsureNativeSystems();
        siblingBowShock = transform.parent != null ? transform.parent.GetComponentInChildren<MeteorBowShock>(true) : null;
        ApplyParticleSettings();
        currentLod = -1;
        UpdateLod(forceApply: true);
        if (fireballPS != null && !fireballPS.isPlaying) fireballPS.Play(false);
        if (debrisPS != null && enableDebrisAndSparks && !debrisPS.isPlaying) debrisPS.Play(false);
#if UNITY_EDITOR
        SceneView.duringSceneGui -= OnSceneGui;
        SceneView.duringSceneGui += OnSceneGui;
#endif
    }

    private void OnDisable()
    {
#if UNITY_EDITOR
        SceneView.duringSceneGui -= OnSceneGui;
#endif
        if (fireballPS != null) fireballPS.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
        if (debrisPS != null) debrisPS.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
    }

    private void OnDestroy()
    {
#if UNITY_EDITOR
        SceneView.duringSceneGui -= OnSceneGui;
#endif
        DestroyChild(ref fireballObj);
        DestroyChild(ref debrisObj);
    }

    private void OnValidate()
    {
        fireballCount = Mathf.Clamp(fireballCount, 4, 32);
        spawnRadiusMin = Mathf.Clamp(spawnRadiusMin, 0.5f, 12f);
        spawnRadiusMax = Mathf.Clamp(Mathf.Max(spawnRadiusMax, spawnRadiusMin + 0.3f), 1f, 16f);
        fireballSizeMin = Mathf.Clamp(fireballSizeMin, 0.2f, 3f);
        fireballSizeMax = Mathf.Clamp(Mathf.Max(fireballSizeMax, fireballSizeMin + 0.05f), 0.3f, 5f);
        trailSegments = Mathf.Clamp(trailSegments, 6, 20);
        debrisCount = Mathf.Clamp(debrisCount, 8, 80);
        lod1Distance = Mathf.Clamp(lod1Distance, 5f, 1995f);
        lod2Distance = Mathf.Clamp(Mathf.Max(lod2Distance, lod1Distance + 5f), 10f, 2000f);
        cullDistance = cullDistance > 0.01f ? Mathf.Clamp(Mathf.Max(cullDistance, lod2Distance + 10f), 20f, 2000f) : 0f;
        forceLodPreview = Mathf.Clamp(forceLodPreview, -1, 2);
        configDirty = true;
    }

    public void RefreshLodNow()
    {
        UpdateLod(forceApply: true);
    }

    public void ResetAndPrewarm()
    {
        EnsureNativeSystems();
        ApplyParticleSettings();
        currentLod = -1;
        UpdateLod(forceApply: true);
        if (fireballPS != null) { fireballPS.Clear(false); fireballPS.Play(false); }
        if (debrisPS != null) { debrisPS.Clear(false); if (enableDebrisAndSparks) debrisPS.Play(false); }
    }

    private void Update()
    {
        if (configDirty)
        {
            EnsureNativeSystems();
            ApplyParticleSettings();
            currentLod = -1;
        }
        UpdateLod(forceApply: false);
    }

#if UNITY_EDITOR
    private void OnSceneGui(SceneView sv)
    {
        if (!Application.isPlaying && this != null && isActiveAndEnabled) UpdateLod(forceApply: false);
    }
#endif

    private static void DestroyChild(ref GameObject go)
    {
        if (go == null) return;
        if (Application.isPlaying) Destroy(go); else DestroyImmediate(go);
        go = null;
    }

    private void EnsureNativeSystems()
    {
        CreateOrGetPS("_Native_SecondaryFireballs", ref fireballObj, ref fireballPS, ref fireballPSR);
        CreateOrGetPS("_Native_DebrisSparks", ref debrisObj, ref debrisPS, ref debrisPSR);
    }

    private void CreateOrGetPS(string name, ref GameObject go, ref ParticleSystem ps, ref ParticleSystemRenderer psr)
    {
        if (go == null)
        {
            go = new GameObject(name) { hideFlags = HideFlags.HideAndDontSave };
            go.transform.SetParent(transform, false);
            ps = go.AddComponent<ParticleSystem>();
            psr = go.GetComponent<ParticleSystemRenderer>();
        }
        else
        {
            if (ps == null) ps = go.GetComponent<ParticleSystem>();
            if (psr == null) psr = go.GetComponent<ParticleSystemRenderer>();
        }

        psr.shadowCastingMode = ShadowCastingMode.Off;
        psr.receiveShadows = false;
        psr.lightProbeUsage = LightProbeUsage.Off;
        psr.reflectionProbeUsage = ReflectionProbeUsage.Off;
        psr.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
    }

    private static readonly AnimationCurve FireSize = new AnimationCurve(new Keyframe(0f, 1.05f), new Keyframe(1f, 0.42f));
    private static readonly AnimationCurve TrailWidth = new AnimationCurve(new Keyframe(0f, 0.50f), new Keyframe(0.35f, 1.05f), new Keyframe(1f, 0.52f));
    private static readonly Gradient FragmentFade = CreateFragmentFade();
    private Gradient debrisColors;
    private float cachedRockSplit;

    private static Gradient CreateFragmentFade()
    {
        Gradient fg = new Gradient();
        fg.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.12f), new GradientAlphaKey(1f, 0.68f), new GradientAlphaKey(0f, 1f) }
        );
        return fg;
    }

    private void ApplyParticleSettings()
    {
        configDirty = false;
        if (fireballPS == null || debrisPS == null) return;

        float life = Mathf.Max(fragmentLifetime, 0.3f);
        if (followRainParent) life = rainLife; // 保留原发射频率，缩短存活时间
        float outerR = Mathf.Max(spawnRadiusMax, 0.5f);
        float ringThick = Mathf.Clamp((spawnRadiusMax - spawnRadiusMin) / outerR, 0.15f, 1f);

        // 1) 次生小火球 + 内置波浪烟火拖尾（1 个原生 C++ ParticleSystem）
        var fm = fireballPS.main;
        fm.loop = true;
        fm.prewarm = false;
        var space = followRainParent ? ParticleSystemSimulationSpace.Local : ParticleSystemSimulationSpace.World;
        fm.simulationSpace = space;
        if (followRainParent) fm.scalingMode = ParticleSystemScalingMode.Hierarchy;
        fm.emitterVelocityMode = ParticleSystemEmitterVelocityMode.Transform;
        fm.maxParticles = Mathf.Clamp(fireballCount + 10, 12, 40); // 严格收紧上限，为 50 颗同屏留足内存余量
        fm.startLifetime = new ParticleSystem.MinMaxCurve(life * 0.72f, life * 1.32f);
        float speed = followRainParent ? rainSpeed : 1f;
        fm.startSpeed = new ParticleSystem.MinMaxCurve(1.8f * speed,4.2f * speed);
        fm.startSize = new ParticleSystem.MinMaxCurve(fireballSizeMin, fireballSizeMax);
        fm.startColor = Color.white;
        fm.gravityModifier = 0f;

        var fShape = fireballPS.shape;
        fShape.enabled = true;
        fShape.shapeType = ParticleSystemShapeType.Cone;
        fShape.angle = followRainParent ? 10f : 26f;
        fShape.radius = outerR;
        fShape.radiusThickness = ringThick;
        fShape.position = new Vector3(0f, 0f, spawnAxialSpread * 0.22f);
        fShape.randomDirectionAmount = followRainParent ? 0.04f : 0.18f;

        // 第二镜由母体变换带动碎片，局部 +Z 指向尾部，避免重复继承相机补偿速度。
        var fInherit = fireballPS.inheritVelocity;
        fInherit.enabled = !followRainParent;
        fInherit.mode = ParticleSystemInheritVelocityMode.Initial;
        fInherit.curveMultiplier = inheritFallRatio;

        var fDrag = fireballPS.limitVelocityOverLifetime;
        fDrag.enabled = true;
        fDrag.limit = 999f;
        fDrag.dampen = 0f;
        fDrag.drag = new ParticleSystem.MinMaxCurve(0.55f);
        fDrag.multiplyDragByParticleSize = false;
        fDrag.multiplyDragByParticleVelocity = false;

        var fNoise = fireballPS.noise;
        fNoise.enabled = turbulenceWeave > 0.01f;
        fNoise.strength = turbulenceWeave * (followRainParent ? 0.12f * rainNoise : 1.15f);
        fNoise.frequency = 0.26f;
        fNoise.scrollSpeed = 0.55f;
        fNoise.damping = false;
        fNoise.quality = ParticleSystemNoiseQuality.Medium;

        var fCol = fireballPS.colorOverLifetime;
        fCol.enabled = true;
        fCol.color = FragmentFade;

        var fSize = fireballPS.sizeOverLifetime;
        fSize.enabled = true;
        fSize.size = new ParticleSystem.MinMaxCurve(1f, FireSize);

        // 内置 Trails 模块（C++ 底层拼接波浪丝带）
        var fTrail = fireballPS.trails;
        fTrail.enabled = true;
        fTrail.mode = ParticleSystemTrailMode.PerParticle;
        fTrail.ratio = 1f;
        fTrail.worldSpace = !followRainParent;
        fTrail.dieWithParticles = true;
        fTrail.sizeAffectsWidth = true;
        fTrail.sizeAffectsLifetime = false;
        fTrail.inheritParticleColor = true;
        fTrail.textureMode = ParticleSystemTrailTextureMode.Stretch;
        fTrail.lifetime = new ParticleSystem.MinMaxCurve(followRainParent ? rainTrail : Mathf.Clamp(previewWindSpeed * 0.022f, 0.25f, 0.85f));
        fTrail.widthOverTrail = new ParticleSystem.MinMaxCurve(trailWidthScale, TrailWidth);
        fTrail.colorOverTrail = Color.white;

        fireballPSR.renderMode = poolFireballs ? ParticleSystemRenderMode.None : ParticleSystemRenderMode.Stretch; // 第二镜保留各自的原生拖带历史
        fireballPSR.lengthScale = fireballStretch;
        fireballPSR.velocityScale = 0.03f;
        fireballPSR.cameraVelocityScale = 0f;
        fireballPSR.sharedMaterial = fireballMaterial;
        fireballPSR.trailMaterial = trailMaterial;
        fireballPSR.SetActiveVertexStreams(ParticleStreams);

        // 2) 焦黑碎岩渣 + 飞溅火星（独立轻量原生 ParticleSystem）
        var dm = debrisPS.main;
        dm.loop = true;
        dm.prewarm = false;
        dm.simulationSpace = space;
        if (followRainParent) dm.scalingMode = ParticleSystemScalingMode.Hierarchy;
        dm.emitterVelocityMode = ParticleSystemEmitterVelocityMode.Transform;
        dm.maxParticles = Mathf.Clamp(debrisCount + 12, 16, 64);
        dm.startLifetime = new ParticleSystem.MinMaxCurve(life * 0.55f, life * 1.15f);
        dm.startSpeed = new ParticleSystem.MinMaxCurve(2.5f * speed,7.5f * speed);
        dm.startSize = new ParticleSystem.MinMaxCurve(debrisSizeScale * 0.45f, debrisSizeScale * 1.25f);
        dm.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        dm.gravityModifier = 0f;

        // StartColor Fixed 双段色带随机抽选：R=0 焦黑碎岩 / R=1 飞溅火星（零 C# 逻辑，1 Draw Call）
        float rockSplit = Mathf.Clamp(1f - sparkRatio, 0.02f, 0.98f);
        if (debrisColors == null || cachedRockSplit != rockSplit)
        {
            debrisColors = new Gradient { mode = GradientMode.Fixed };
            debrisColors.SetKeys(
                new[] { new GradientColorKey(new Color(0f, 0.78f, 1f, 1f), rockSplit), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 1f) }
            );
            cachedRockSplit = rockSplit;
        }
        dm.startColor = new ParticleSystem.MinMaxGradient(debrisColors) { mode = ParticleSystemGradientMode.RandomColor };

        var dShape = debrisPS.shape;
        dShape.enabled = true;
        dShape.shapeType = ParticleSystemShapeType.Cone;
        dShape.angle = followRainParent ? 14f : 32f;
        dShape.radius = outerR * 0.95f;
        dShape.radiusThickness = Mathf.Clamp(ringThick * 1.2f, 0.25f, 1f);
        dShape.position = new Vector3(0f, 0f, spawnAxialSpread * 0.42f);
        dShape.randomDirectionAmount = followRainParent ? 0.09f : 0.45f;

        var dInherit = debrisPS.inheritVelocity;
        dInherit.enabled = !followRainParent;
        dInherit.mode = ParticleSystemInheritVelocityMode.Initial;
        dInherit.curveMultiplier = inheritFallRatio * 0.72f;

        var dDrag = debrisPS.limitVelocityOverLifetime;
        dDrag.enabled = true;
        dDrag.limit = 999f;
        dDrag.dampen = 0f;
        dDrag.drag = new ParticleSystem.MinMaxCurve(0.85f);
        dDrag.multiplyDragByParticleSize = false;
        dDrag.multiplyDragByParticleVelocity = false;

        var dRot = debrisPS.rotationOverLifetime;
        dRot.enabled = true;
        dRot.z = new ParticleSystem.MinMaxCurve(-6.5f, 6.5f);

        var dNoise = debrisPS.noise;
        dNoise.enabled = turbulenceWeave > 0.01f;
        dNoise.strength = turbulenceWeave * (followRainParent ? 0.18f * rainNoise : 1.55f);
        dNoise.frequency = 0.35f;
        dNoise.scrollSpeed = 0.7f;
        dNoise.damping = false;
        dNoise.quality = ParticleSystemNoiseQuality.Low;

        var dCol = debrisPS.colorOverLifetime;
        dCol.enabled = true;
        dCol.color = FragmentFade;

        debrisPSR.renderMode = ParticleSystemRenderMode.Billboard;
        debrisPSR.sharedMaterial = debrisMaterial;
        debrisPSR.SetActiveVertexStreams(ParticleStreams);
    }

    private void UpdateLod(bool forceApply)
    {
        int targetLod;
        if (syncLodWithBowShock && (siblingBowShock != null || (transform.parent != null && (siblingBowShock = transform.parent.GetComponentInChildren<MeteorBowShock>(true)) != null))
            && siblingBowShock.CurrentLodLevel >= 0)
        {
            // 直接复用同级 MeteorBowShock 已算好的相机距离与 LOD 档位，消除重复开方测距
            lastCamDistance = siblingBowShock.CurrentCameraDistance;
            targetLod = siblingBowShock.CurrentLodLevel;
            culledByDistance = targetLod >= 3;
        }
        else
        {
            lastCamDistance = ResolveCameraDistance();
            targetLod = ComputeLodTier(lastCamDistance);
        }
        if (!forceApply && targetLod == currentLod) return;
        currentLod = targetLod;

        float life = Mathf.Max(fragmentLifetime, 0.3f);
        float baseFbRate = fireballCount / life;
        float baseDbRate = enableDebrisAndSparks ? (debrisCount / life) : 0f;
        float baseMinDist = followRainParent ? 0.08f : Mathf.Lerp(1.1f, 0.32f, Mathf.InverseLerp(6f, 20f, trailSegments));

        if (fireballPS != null)
        {
            var em = fireballPS.emission;
            var tr = fireballPS.trails;
            switch (currentLod)
            {
                case 0: em.rateOverTime = baseFbRate; tr.minVertexDistance = baseMinDist; break;
                case 1: em.rateOverTime = baseFbRate * 0.58f; tr.minVertexDistance = baseMinDist * 2.1f; break;
                case 2: em.rateOverTime = baseFbRate * 0.30f; tr.minVertexDistance = baseMinDist * 3.2f; break;
                default: em.rateOverTime = 0f; break;
            }
            fireballPSR.enabled = currentLod < 3 && fireballMaterial != null;
        }

        if (debrisPS != null)
        {
            var em = debrisPS.emission;
            switch (currentLod)
            {
                case 0: em.rateOverTime = baseDbRate; break;
                case 1: em.rateOverTime = baseDbRate * 0.40f; break;
                default: em.rateOverTime = 0f; break; // LOD 2 / LOD 3 停发碎岩，省 1 Draw Call
            }
            debrisPSR.enabled = currentLod < 2 && enableDebrisAndSparks && debrisMaterial != null;
        }

        if (fireballPSR != null && currentLod < 3)
        {
            if (currentLod == 0)
            {
                fireballPSR.SetPropertyBlock(null); // LOD 0 清空 PropertyBlock，保持 100% SRP Batcher 兼容
            }
            else
            {
                if (mpb == null) mpb = new MaterialPropertyBlock();
                mpb.SetFloat(IdLodTier, currentLod);
                fireballPSR.SetPropertyBlock(mpb);
            }
        }
    }

    private float ResolveCameraDistance()
    {
        Vector3 p = transform.position;
        float bestSqr = float.MaxValue;
        Camera mainCam = Camera.main;
        if (Application.isPlaying)
        {
            if (mainCam != null) bestSqr = (mainCam.transform.position - p).sqrMagnitude;
        }
        else
        {
#if UNITY_EDITOR
            SceneView sv = SceneView.lastActiveSceneView;
            if (sv != null && sv.camera != null) bestSqr = (sv.camera.transform.position - p).sqrMagnitude;
#endif
            if (mainCam != null) bestSqr = Mathf.Min(bestSqr,(mainCam.transform.position - p).sqrMagnitude);
        }
        return bestSqr < float.MaxValue * 0.5f ? Mathf.Sqrt(bestSqr) : 0f;
    }

    private int ComputeLodTier(float dist)
    {
        bool useLod = enableLod; float d1 = lod1Distance, d2 = lod2Distance, dCull = cullDistance; int forced = forceLodPreview;
        if (syncLodWithBowShock && siblingBowShock != null)
        {
            useLod = siblingBowShock.enableLod; d1 = siblingBowShock.lod1Distance; d2 = siblingBowShock.lod2Distance; dCull = siblingBowShock.cullDistance; forced = siblingBowShock.forceLodPreview;
        }

        if (!useLod) { culledByDistance = false; return 0; }
        if (forced >= 0) { culledByDistance = false; return Mathf.Clamp(forced, 0, 2); }

        culledByDistance = dCull > d2 + 5f && dist >= (culledByDistance ? dCull - LodHysteresis : dCull + LodHysteresis);
        if (culledByDistance) return 3;

        float d1Out = Mathf.Max(d1 - LodHysteresis, 1f), d2Out = Mathf.Max(d2 - LodHysteresis, d1 + 1f);
        return currentLod == 2 ? (dist < d2Out ? (dist < d1Out ? 0 : 1) : 2)
             : currentLod == 1 ? (dist >= d2 ? 2 : (dist < d1Out ? 0 : 1))
             : (dist >= d2 ? 2 : (dist >= d1 ? 1 : 0));
    }
}
