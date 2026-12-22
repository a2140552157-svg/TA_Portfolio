using Stage3BgRainLayer = BurstSequenceController.Stage3BgRainLayer;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

internal sealed class Stage3BackgroundRain
{
    internal struct Config
    {
        public Stage3BgRainLayer midLayer, farLayer;
        public float midBaseScale, farBaseScale;
        public int seed;
        public bool continuous;
        public Color trailTint;
        public float trailSpeed;
        public bool trailEnabled;
        public float trailRatio, trailWidthScale, trailLength;
        public float trailBrightness, trailOpacity, trailFireScale;
    }

    sealed class Slot
    {
        public MeteorBowShock bow;
        public Transform root;
        public MeshRenderer renderer;
        public Vector3 from, to;
        public float phase, rate, trailScale, phaseOffset;
        public uint motionKey;
        public bool continuous;
        public bool hasTrail;
        public uint trailKey;
    }

    readonly Slot[] mid = new Slot[64], far = new Slot[64];
    MaterialPropertyBlock phaseBlock;
    static readonly int DynamicStrengthId = Shader.PropertyToID("_DynamicStrength");
    struct LayoutState
    {
        public Vector3 position;
        public Quaternion rotation;
        public Vector4 projection, scales;
        public float distance;
        public int seed;
        public bool continuous;
        public Stage3BgRainLayer mid, far;

        static bool Same(in Stage3BgRainLayer a, in Stage3BgRainLayer b) =>
            a.enabled == b.enabled && a.count == b.count && a.depthMulRange.Equals(b.depthMulRange)
            && a.brightness == b.brightness && a.opacity == b.opacity && a.tint.Equals(b.tint)
            && a.widthScale == b.widthScale && a.lengthScale == b.lengthScale && a.fallSpeed == b.fallSpeed
            && a.halfWidth == b.halfWidth && a.maxTiltDeg == b.maxTiltDeg && a.scatter == b.scatter && a.sizeVariation == b.sizeVariation;

        public bool Matches(in LayoutState next) =>
            position.Equals(next.position) && rotation.Equals(next.rotation) && projection.Equals(next.projection)
            && scales.Equals(next.scales) && distance == next.distance && seed == next.seed && continuous == next.continuous
            && Same(mid, next.mid) && Same(far, next.far);
    }
    LayoutState lastLayout;
    bool layoutValid;
    const int TrailSteps = 30;
    readonly ParticleSystem.Particle[] trailBuffer = new ParticleSystem.Particle[64 * TrailSteps];
    ParticleSystem trailPs, trailTemplate;
    ParticleSystemRenderer trailRenderer;
    Material trailMat, trailOriginal;
    MaterialPropertyBlock trailBlock;
    static readonly int FireAgeId = Shader.PropertyToID("_FireAgeScale"), BrightnessId = Shader.PropertyToID("_RainBrightness"), TintId = Shader.PropertyToID("_RainTint");
    Vector4 lastTrailTint;
    float lastFireScale, lastBrightness;
    bool trailBlockValid;
    Vector3 trailRight, trailUp;
    float trailSize, trailSpan, trailWidth, trailSpeed;
    float trailOffset;
    bool continuousTrail;
    Color32 trailColor;
    bool trailActive;
    static readonly int ExternalId = Shader.PropertyToID("_UseExternalPhase"), PhaseId = Shader.PropertyToID("_FlowPhase");
    GameObject pool;
    MeteorBowShock source;
    Material original, midMat, farMat;
    int midCount, farCount;
    float entrance, flowSpeed;
    static readonly int LateDrawId = Shader.PropertyToID("_Stage3RainAfterPost");

    static readonly HashSet<Stage3BackgroundRain> activePools = new HashSet<Stage3BackgroundRain>();
    internal static bool HasActiveRain => activePools.Count > 0;
    public bool IsVisible => pool && pool.activeSelf && midCount + farCount > 0;

    static Material CreateMaterial(Material template, bool distant)
    {
        var mat = new Material(template)
        {
            hideFlags = HideFlags.HideAndDontSave, enableInstancing = true, renderQueue = distant ? 2994 : 2995
        };
        mat.SetFloat(LateDrawId, 1f);
        if (mat.HasProperty("_AdditiveMix")) mat.SetFloat("_AdditiveMix", Mathf.Clamp(mat.GetFloat("_AdditiveMix"), 0.42f, 0.62f));
        return mat;
    }

    bool EnsurePool(MonoBehaviour host, Transform template)
    {
        var bow = template.GetComponentInChildren<MeteorBowShock>(true);
        if (!bow || !bow.TryGetComponent<MeshRenderer>(out var renderer) || !renderer.sharedMaterial) return false;
        if (pool && source == bow && original == renderer.sharedMaterial && midMat && farMat) return true;
        Dispose();
        source = bow;
        original = renderer.sharedMaterial;
        pool = new GameObject("Stage3_BackgroundRain") { hideFlags = HideFlags.HideAndDontSave };
        pool.SetActive(false);
        var scene = host.gameObject.scene;
        if (scene.isLoaded && scene != pool.scene) SceneManager.MoveGameObjectToScene(pool, scene);
        midMat = CreateMaterial(original, false);
        farMat = CreateMaterial(original, true);
        flowSpeed = original.HasProperty("_FlowSpeed") ? original.GetFloat("_FlowSpeed") : 2.65f;
        return true;
    }

    Slot CreateSlot(bool distant)
    {
        // 首次创建时先设置几何参数，再随父节点一起启用。
        var go = Object.Instantiate(source.gameObject, pool.transform, false);
        go.hideFlags = HideFlags.HideAndDontSave;
        go.SetActive(false);
        foreach (Transform child in go.transform) child.gameObject.SetActive(false);
        var bow = go.GetComponent<MeteorBowShock>();
        bow.enabled = true;
        bow.enableLod = true;
        bow.forceLodPreview = distant ? 2 : 1;
        bow.detailedMidRain = false;
        bow.cullDistance = 0f;
        bow.syncParentSmokeLod = false;
        bow.respondToFallSpeed = false;
        bow.useRainPathSpeed = false;
        bow.shellLength = 17f;
        bow.tailFlare = 0.14f;
        var renderer = go.GetComponent<MeshRenderer>();
        renderer.sharedMaterial = distant ? farMat : midMat;
        return new Slot { bow = bow, root = go.transform, renderer = renderer };
    }

    static float Hash(uint x)
    {
        unchecked
        {
            x ^= x >> 16;
            x *= 0x7feb352du;
            x ^= x >> 15;
            x *= 0x846ca68bu;
            return (x >> 8) * (1f / 16777216f);
        }
    }

    //--------------------按视口分层布置，两端保持相同相机深度--------------------
    static bool Visible(in Stage3BgRainLayer layer) => layer.enabled && layer.count > 0 && layer.opacity > 0.001f;

    public void Update(MonoBehaviour host, Camera cam, CloudEyeScreenSpaceMeteor giant, Transform template, ParticleSystem trailSource, float time, float progress, in Config cfg)
    {
        if (!cam || !template || (!Visible(cfg.midLayer) && !Visible(cfg.farLayer)))
        {
            Hide();
            return;
        }
        float distance = giant ? Vector3.Distance(cam.transform.position, giant.CurrentWorldCenter) : 300f;
        if (distance < 1f) distance = 300f;
        float limit = cam.farClipPlane * 0.86f;
        if (Mathf.Max(cam.nearClipPlane + 1f, distance * 1.05f) >= limit || !EnsurePool(host, template))
        {
            Hide();
            return;
        }
        entrance = Mathf.SmoothStep(0f, 1f, progress / 0.06f);
        var layout = new LayoutState
        {
            position = cam.transform.position, rotation = cam.transform.rotation, distance = distance,
            projection = new Vector4(cam.fieldOfView, cam.aspect, cam.nearClipPlane, limit),
            scales = new Vector4(cfg.midBaseScale, cfg.farBaseScale, cfg.trailRatio, 0f),
            seed = cfg.seed, continuous = cfg.continuous, mid = cfg.midLayer, far = cfg.farLayer
        };
        if (!layoutValid || !lastLayout.Matches(layout))
        {
            Layout(mid, ref midCount, cfg.midLayer, cfg.midBaseScale, false, cam, distance, limit, time, cfg);
            Layout(far, ref farCount, cfg.farLayer, cfg.farBaseScale, true, cam, distance, limit, time, cfg);
            lastLayout = layout;
            layoutValid = true;
        }
        if (!pool.activeSelf) pool.SetActive(true);
        if (IsVisible) activePools.Add(this);
        else activePools.Remove(this);
        PrepareTrail(trailSource, cam, time, cfg);
        SetFlowTime(time);
    }

    void Layout(Slot[] slots, ref int previous, in Stage3BgRainLayer layer, float baseScale, bool distant, Camera cam, float distance, float limit, float time, in Config cfg)
    {
        int count = Visible(layer) ? Mathf.Clamp(layer.count, 0, slots.Length) : 0;
        for (int i = count; i < previous; i++) if (slots[i]?.root) slots[i].root.gameObject.SetActive(false);
        previous = count;
        if (count == 0) return;
        Transform camera = cam.transform;
        Vector3 pos = camera.position, right = camera.right, up = camera.up, forward = camera.forward;
        float tan = Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad);
        float horizon = Mathf.Clamp(0.5f - forward.y / (2f * tan * Mathf.Max(0.01f, up.y)), 0.04f, 0.5f);
        Color tint = layer.tint * (layer.brightness * 1.25f);
        tint.a = Mathf.Clamp(layer.opacity * 0.94f, 0.02f, 0.98f);
        float strength = Mathf.Clamp(0.65f + layer.brightness * 0.42f, 0.45f, 2f);
        float width = layer.widthScale * 1.55f, length = layer.lengthScale * 2.15f;
        float nearZ = Mathf.Clamp(distance * Mathf.Max(1.05f, layer.depthMulRange.x), cam.nearClipPlane + 1f, limit);
        float farZ = Mathf.Clamp(distance * Mathf.Max(layer.depthMulRange.x, layer.depthMulRange.y), nearZ, limit);
        Material mat = distant ? farMat : midMat;
        if (mat.HasProperty(DynamicStrengthId) && mat.GetFloat(DynamicStrengthId) != strength) mat.SetFloat(DynamicStrengthId, strength);
        for (int i = 0; i < count; i++)
        {
            Slot slot = slots[i];
            if (slot == null || !slot.bow) slot = slots[i] = CreateSlot(distant);
            MeteorBowShock bow = slot.bow;
            bool changed = bow.rainTint != (Vector4)tint || bow.editDynamicStrength != strength;
            bow.rainTint = tint;
            bow.idleStrength = bow.maxSpeedStrength = bow.editDynamicStrength = strength;
            uint key = unchecked((uint)cfg.seed * 997u + (uint)i * 17u + (distant ? 7919u : 0u));
            float cell = (i + Mathf.Lerp(0.15f, 0.85f, Hash(key))) / count;
            float group = (Hash(key / 3u + 19u) * 2f - 1f) * 0.8f + (Hash(key + 11u) - 0.5f) * 0.9f;
            if (i > 0 && i < count - 1) cell = Mathf.Clamp01(cell + layer.scatter * group / count);
            float x = (cell * 2f - 1f) * layer.halfWidth;
            float top = Mathf.Lerp(0.62f, 0.96f, Hash(key + 1));
            float bottom = horizon + Mathf.Lerp(-0.04f, 0.05f, Hash(key + 2));
            float depth = Mathf.Lerp(nearZ, farZ, Hash(key + 3));
            float height = 2f * tan * depth;
            float tilt = Mathf.Tan(layer.maxTiltDeg * Mathf.Deg2Rad * (x / layer.halfWidth) * Hash(key + 4));
            slot.from = pos + forward * depth + height * (right * (x * cam.aspect) + up * (top - 0.5f));
            slot.to = slot.from + height * (top - bottom) * (right * tilt - up);
            slot.root.rotation = Quaternion.LookRotation(slot.from - slot.to, forward);
            float wJitter = Mathf.Lerp(1f - layer.sizeVariation * 0.55f, 1f + layer.sizeVariation * 0.65f, Hash(key + 5));
            float lJitter = Mathf.Lerp(1f - layer.sizeVariation * 0.65f, 1f + layer.sizeVariation * 0.85f, Hash(key + 13));
            float scale = depth / 120f * baseScale;
            slot.root.localScale = new Vector3(width * wJitter, width * wJitter, length * lJitter) * scale;
            slot.trailScale = scale * 0.65f; // 仅补偿透视，独立于火头的宽度和随机起伏
            slot.phase = Hash(key + 6);
            slot.hasTrail = !distant && Hash(key + 9) < cfg.trailRatio;
            slot.trailKey = unchecked(key * 131u);
            float rate = layer.fallSpeed * Mathf.Lerp(0.72f, 1.32f, Hash(key + 7)) / 2.4f;
            // 调速瞬间保持当前位置，时间轴回放始终使用原始种子。
            if (!cfg.continuous || !slot.continuous || key != slot.motionKey) slot.phaseOffset = 0f;
            else if (rate != slot.rate) slot.phaseOffset = Mathf.Repeat(slot.phaseOffset + time * (slot.rate - rate), 1f);
            slot.continuous = cfg.continuous;
            slot.motionKey = key;
            slot.rate = rate;
            if (!slot.root.gameObject.activeSelf) slot.root.gameObject.SetActive(true);
            else if (changed && bow.isActiveAndEnabled) bow.RefreshLodNow();
        }
    }

    public void SetFlowTime(float time)
    {
        if (!IsVisible) return;
        phaseBlock ??= new MaterialPropertyBlock();
        Move(mid, midCount, time);
        Move(far, farCount, time);
        if (trailActive && trailPs) WriteTrails(time);
    }

    void Move(Slot[] slots, int count, float time)
    {
        for (int i = 0; i < count; i++)
        {
            Slot slot = slots[i];
            if (!slot.bow) { layoutValid = false; continue; }
            float u = Mathf.Repeat(time * slot.rate + slot.phase + slot.phaseOffset, 1f);
            slot.root.position = Vector3.Lerp(slot.from, slot.to, u);
            float fade = Mathf.SmoothStep(0f, 1f, u / 0.08f) * (1f - Mathf.SmoothStep(0f, 1f, (u - 0.82f) / 0.18f));
            // 同步壳内流动，确保时间轴回拖时不受 Shader 全局时间影响。
            slot.renderer.GetPropertyBlock(phaseBlock);
            slot.bow.WriteImpactFade(phaseBlock, fade * entrance);
            phaseBlock.SetFloat(ExternalId, 1f);
            phaseBlock.SetFloat(PhaseId, time * flowSpeed + slot.phase);
            slot.renderer.SetPropertyBlock(phaseBlock);
        }
    }

    //--------------------第三镜中景共享火烟拖尾--------------------
    void ReleaseTrail()
    {
        if (trailPs)
        {
            trailPs.gameObject.SetActive(false);
            Release(trailPs.gameObject);
        }
        Release(trailMat);
        trailPs = trailTemplate = null;
        trailRenderer = null;
        trailMat = trailOriginal = null;
        trailActive = continuousTrail = false;
    }

    void CreateTrail(ParticleSystem template, Material material)
    {
        ReleaseTrail();
        trailTemplate = template;
        trailOriginal = material;
        trailPs = Object.Instantiate(template, pool.transform, false);
        trailPs.name = "Stage3_RainMidSmokePool";
        trailPs.gameObject.hideFlags = HideFlags.HideAndDontSave;
        foreach (Transform child in trailPs.transform) child.gameObject.SetActive(false);
        trailPs.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
        trailPs.transform.localScale = Vector3.one;
        trailPs.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = trailPs.main;
        main.playOnAwake = false;
        main.prewarm = false;
        main.stopAction = ParticleSystemStopAction.None;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.scalingMode = ParticleSystemScalingMode.Local;
        main.startRotation3D = false;
        main.maxParticles = trailBuffer.Length;
        var emission = trailPs.emission;
        emission.enabled = false;
        var custom = trailPs.customData;
        custom.enabled = false;
        var trails = trailPs.trails;
        trails.enabled = false;
        var subEmitters = trailPs.subEmitters;
        subEmitters.enabled = false;

        trailRenderer = trailPs.GetComponent<ParticleSystemRenderer>();
        trailRenderer.renderMode = ParticleSystemRenderMode.Billboard;
        trailRenderer.alignment = ParticleSystemRenderSpace.View;
        trailRenderer.sortMode = ParticleSystemSortMode.Distance;
        trailRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        trailRenderer.SetActiveVertexStreams(new List<ParticleSystemVertexStream>
        {
            ParticleSystemVertexStream.Position, ParticleSystemVertexStream.Tangent, ParticleSystemVertexStream.Normal, ParticleSystemVertexStream.Color,
            ParticleSystemVertexStream.UV, ParticleSystemVertexStream.AgePercent, ParticleSystemVertexStream.Center, ParticleSystemVertexStream.SizeXY
        });
        trailMat = new Material(material) { hideFlags = HideFlags.HideAndDontSave, renderQueue = 2994 };
        if (trailMat.HasProperty(LateDrawId)) trailMat.SetFloat(LateDrawId, 1f);
        trailRenderer.sharedMaterial = trailMat;
        trailBlock ??= new MaterialPropertyBlock();
        trailBlockValid = false;
        trailBlock.SetFloat("_PooledTrail", 0f);
        trailBlock.SetFloat("_MidTrail", 1f);
        trailBlock.SetFloat("_ImpactTrailFade", 1f);
        var sourceMain = template.main;
        trailSize = sourceMain.startSize.Evaluate(0f, 0.5f);
        trailColor = sourceMain.startColor.Evaluate(0.5f, 0.5f);
        trailPs.gameObject.SetActive(true);
    }

    void ClearTrail()
    {
        if (trailActive && trailPs)
        {
            trailPs.Clear(false);
            trailRenderer.enabled = false;
        }
        trailActive = false;
    }

    void PrepareTrail(ParticleSystem template, Camera cam, float time, in Config cfg)
    {
        if (!cfg.trailEnabled || cfg.trailRatio <= 0.001f || cfg.trailOpacity <= 0.001f || midCount == 0 ||
            !template || !template.TryGetComponent<ParticleSystemRenderer>(out var renderer) || !renderer.sharedMaterial)
        {
            ClearTrail();
            return;
        }
        if (!trailPs || !trailMat || trailTemplate != template || trailOriginal != renderer.sharedMaterial) CreateTrail(template, renderer.sharedMaterial);
        trailActive = true;
        trailRenderer.enabled = true;
        trailRight = cam.transform.right;
        trailUp = cam.transform.up;
        trailSpan = Mathf.Clamp(cfg.trailLength * 0.28f, 0.04f, 0.72f);
        trailWidth = Mathf.Abs(template.transform.localScale.x) * cfg.trailWidthScale * trailSize * 1.45f;
        if (!cfg.continuous || !continuousTrail) trailOffset = 0f;
        else if (trailSpeed != cfg.trailSpeed) trailOffset += time * (trailSpeed - cfg.trailSpeed);
        continuousTrail = cfg.continuous;
        trailSpeed = cfg.trailSpeed;
        var tint = new Vector4(cfg.trailTint.r, cfg.trailTint.g, cfg.trailTint.b, Mathf.Clamp(cfg.trailOpacity, 0.05f, 0.94f));
        if (trailBlockValid && lastTrailTint.Equals(tint) && lastFireScale == cfg.trailFireScale && lastBrightness == cfg.trailBrightness) return;
        lastTrailTint = tint;
        lastFireScale = cfg.trailFireScale;
        lastBrightness = cfg.trailBrightness;
        trailBlockValid = true;
        trailBlock.SetFloat(FireAgeId, lastFireScale);
        trailBlock.SetFloat(BrightnessId, lastBrightness);
        trailBlock.SetVector(TintId, tint);
        trailRenderer.SetPropertyBlock(trailBlock);
    }

    void WriteTrails(float time)
    {
        int count = 0;
        float spacing = trailSpan / TrailSteps;
        for (int i = 0; i < midCount; i++)
        {
            Slot slot = mid[i];
            if (!slot.hasTrail || !slot.root) continue;
            float u = Mathf.Repeat(time * slot.rate + slot.phase + slot.phaseOffset, 1f);
            float fade = Mathf.SmoothStep(0f, 1f, u / 0.08f) * (1f - Mathf.SmoothStep(0f, 1f, (u - 0.82f) / 0.18f)) * entrance;
            if (fade <= 0.005f) continue;
            float baseSize = slot.trailScale * trailWidth;
            // 烟丝相对火头向尾端流动，独立调速，不跨越本轮起点。
            float travel = (time * trailSpeed + trailOffset) / 2.4f;
            int head = Mathf.FloorToInt(travel / spacing);
            for (int j = 0; j < TrailSteps; j++)
            {
                int anchor = head - j;
                float behind = Mathf.Max(0f, travel - anchor * spacing);
                if (behind > u) break;
                float sampleU = u - behind;
                float frac = Mathf.Clamp01(behind / trailSpan);
                uint key = unchecked(slot.trailKey + (uint)anchor * 31u);
                Vector3 drift = trailRight * ((Hash(key) - 0.5f) * 0.34f) + trailUp * (0.08f + 0.14f * Hash(key + 1));
                Color32 color = trailColor;
                color.a = (byte)Mathf.RoundToInt(color.a * fade * (1f - frac * 0.35f));
                trailBuffer[count++] = new ParticleSystem.Particle
                {
                    position = Vector3.Lerp(slot.from, slot.to, sampleU) + drift * (frac * baseSize),
                    startLifetime = 1f, remainingLifetime = Mathf.Max(0.01f, 1f - frac),
                    startSize = baseSize * Mathf.Lerp(0.72f, 1.38f, frac) * Mathf.Lerp(0.88f, 1.12f, Hash(key + 2)),
                    rotation = 360f * Hash(key + 3) + frac * (Hash(key + 4) - 0.5f) * 90f,
                    startColor = color, randomSeed = key | 1u
                };
            }
        }
        if (count > 0) trailPs.SetParticles(trailBuffer, count);
        else trailPs.Clear(false);
    }

    public void Hide()
    {
        layoutValid = false;
        activePools.Remove(this);
        ClearTrail();
        if (pool && pool.activeSelf) pool.SetActive(false);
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
        ReleaseTrail();
        Release(pool);
        Release(midMat);
        Release(farMat);
        pool = null;
        source = null;
        original = midMat = farMat = null;
        midCount = farCount = 0;
        System.Array.Clear(mid, 0, mid.Length);
        System.Array.Clear(far, 0, far.Length);
    }
}
