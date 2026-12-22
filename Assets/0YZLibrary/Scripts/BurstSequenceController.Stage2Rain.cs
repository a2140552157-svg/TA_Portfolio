using System;
using System.Collections.Generic;
using UnityEngine;

public sealed partial class BurstSequenceController
{
    public void GetStage2ImpactRange(out float start,out float end)
    {
        var track = Stage2Rain;
        start = Mathf.Clamp(track.impactStartTime,0f,totalDuration - 0.03f);
        end = Mathf.Clamp(track.impactEndTime,start + 0.03f,totalDuration);
    }

    public void GetStage2RainRange(out float start,out float end)
    {
        var track = Stage2Rain;
        if (!track.customTiming)
        {
            start = Mathf.Clamp(cameraCutPullback?.startTime ?? 0f,0f,totalDuration);
            end = totalDuration;
            return;
        }
        start = Mathf.Clamp(track.startTime,0f,totalDuration - 0.03f);
        end = Mathf.Clamp(track.endTime,start + 0.03f,totalDuration);
    }

    private static float SwarmHash01(int seed, int index, int channel)
    {
        unchecked
        {
            uint h = (uint)(seed * 73856093 ^ index * 19349663 ^ channel * 83492791);
            h ^= h >> 16;
            h *= 0x7feb352du;
            h ^= h >> 15;
            h *= 0x846ca68bu;
            h ^= h >> 16;
            return (h & 0x00ffffffu) / 16777215f;
        }
    }

    private static void SetHideFlagsRecursive(GameObject go, HideFlags flags)
    {
        if (go == null) return;
        go.hideFlags = flags;
        Transform tf = go.transform;
        for (int i = 0; i < tf.childCount; i++)
        {
            SetHideFlagsRecursive(tf.GetChild(i).gameObject, flags);
        }
    }

    public Transform ResolveSwarmTemplate()
    {
        if (meteorSwarm != null && meteorSwarm.templateOverride != null)
        {
            return meteorSwarm.templateOverride;
        }
        return ResolveYHSmokeRoot();
    }

    public void RebuildMeteorSwarmPool()
    {
        RestoreMeteorSwarm();
    }

    public void RestoreMeteorSwarm()
    {
        fracturedGround.Hide();
        rainTrailTime = -1f;
        trailSource = null;
        Array.Clear(rainBalls,0,rainBalls.Length);
        Array.Clear(ballBuffers,0,ballBuffers.Length);
        foreach (var pool in rainTrails)
        {
            pool.ps = null;
            pool.particles = Array.Empty<ParticleSystem.Particle>();
            pool.data.Clear();
            pool.trailData = Array.Empty<Vector4>();
            pool.capacity = pool.writeCount = 0;
            pool.customDirty = false;
        }
        rainImpactGroup = impactPlane = null;
        burstFire = null;
        burstFireTime = -1f;
        if (burstFireMaterial != null)
        {
            if (Application.isPlaying) Destroy(burstFireMaterial);
            else DestroyImmediate(burstFireMaterial);
            burstFireMaterial = null;
        }
        if (burstMesh != null)
        {
            if (Application.isPlaying) Destroy(burstMesh);
            else DestroyImmediate(burstMesh);
            burstMesh = null;
        }
        if (burstMaterial != null)
        {
            if (Application.isPlaying) Destroy(burstMaterial);
            else DestroyImmediate(burstMaterial);
            burstMaterial = null;
        }
        for (int i = 0; i < swarmSlots.Count; i++)
        {
            SwarmSlot slot = swarmSlots[i];
            if (slot == null) continue;
            if (slot.bowShock != null) slot.bowShock.RestoreParentSmokeLod();
            if (slot.root != null)
            {
                if (Application.isPlaying) Destroy(slot.root.gameObject);
                else DestroyImmediate(slot.root.gameObject);
            }
        }
        swarmSlots.Clear();

        if (swarmPoolRoot != null)
        {
            if (Application.isPlaying) Destroy(swarmPoolRoot);
            else DestroyImmediate(swarmPoolRoot);
            swarmPoolRoot = null;
        }

        foreach (Material mat in rainSmokeMaterials.Values)
        {
            if (mat == null) continue;
            if (Application.isPlaying) Destroy(mat);
            else DestroyImmediate(mat);
        }
        rainSmokeMaterials.Clear();
        for (int i = 0; i < rainShockMaterials.Length; i++)
        {
            Material mat = rainShockMaterials[i];
            if (mat == null) continue;
            if (Application.isPlaying) Destroy(mat);
            else DestroyImmediate(mat);
            rainShockMaterials[i] = null;
        }
        rainForeground = rainClose = rainMid = rainFar = null;
        swarmPoolTemplateRef = rainPoolTemplateRef = rainPoolSmokeSource = null;
        rainPoolFirstSlot = rainPoolCount = 0;
        stage2RainPrepared = false;
        lastSwarmLodStats = default;
    }

    private void HideAllSwarmSlots(bool keepFracturedGround = false)
    {
        if (!keepFracturedGround) fracturedGround.Hide();
        foreach (var ps in rainBalls) if (ps != null) ps.Clear(false);
        foreach (var pool in rainTrails)
        {
            pool.writeCount = 0;
            pool.customDirty = false;
            pool.data.Clear();
            if (pool.ps != null) pool.ps.Clear(false);
        }
        rainTrailTime = -1f;
        stage2RainPrepared = false;
        burstFireTime = -1f;
        if (burstFire != null && burstFire.gameObject.activeSelf)
        {
            burstFire.Stop(false,ParticleSystemStopBehavior.StopEmittingAndClear);
            burstFire.gameObject.SetActive(false);
        }
        for (int i = 0; i < swarmSlots.Count; i++)
        {
            SwarmSlot slot = swarmSlots[i];
            if (slot == null) continue;
            slot.nextTrailSample = 0;
            if (slot.root == null) continue;
            slot.burstFireEmitted = false;
            if (slot.burst != null) slot.burst.enabled = false;
            if (slot.burstRidges != null) slot.burstRidges.enabled = false;
            if (slot.root.gameObject.activeSelf)
            {
                slot.root.gameObject.SetActive(false);
            }
            slot.wasVisibleInPlay = false;
            slot.lastAgeInPlay = -1f;
        }
    }

    private void EnsureLayeredSwarmPool(int firstRainSlot,int total)
    {
        var track = Stage2Rain;
        Stage2RainSettings rain = track.settings;
        Transform template = firstRainSlot > 0 ? ResolveSwarmTemplate() : null;
        Transform rainTemplate = total > 0 ? (track.templateOverride != null ? track.templateOverride : ResolveYHSmokeRoot()) : null;
        if (template == null) firstRainSlot = 0;
        if (rainTemplate == null) total = 0;
        if (swarmPoolRoot != null && rainPoolFirstSlot == firstRainSlot && rainPoolCount == total &&
            swarmPoolTemplateRef == template && rainPoolTemplateRef == rainTemplate && swarmSlots.Count == firstRainSlot + total &&
            rainPoolSmokeSource == track.rainSmokeSource && (total == 0 || (rainPoolNear == rain.near.count && rainPoolMid == rain.mid.count)))
            return;

        RestoreMeteorSwarm();
        if (firstRainSlot + total == 0) return;
        swarmPoolRoot = new GameObject("[YHSmokeSwarmPool_Transient]");
        swarmPoolRoot.hideFlags = HideFlags.HideAndDontSave;
        swarmPoolRoot.SetActive(false);
        swarmPoolTemplateRef = template;
        rainPoolTemplateRef = rainTemplate;
        rainPoolFirstSlot = firstRainSlot;
        rainPoolCount = total;
        rainPoolNear = rain.near.count;
        rainPoolMid = rain.mid.count;
        rainPoolSmokeSource = track.rainSmokeSource;
        // 共用模板时一次建池，指定不同模板时按各自的槽位范围追加。
        if (firstRainSlot > 0 && (total == 0 || template != rainTemplate)) AppendSwarmSlots(template,firstRainSlot);
        if (total > 0) AppendSwarmSlots(rainTemplate,firstRainSlot + total);
        swarmPoolRoot.SetActive(true);
    }

    private void AppendSwarmSlots(Transform template,int desiredCount)
    {
        // 克隆前临时将模板复原到干净原始缩放与满血粒子发射基准，避免克隆继承预览中缩放/LOD 态
        MeteorBowShock tplBowShock = template.GetComponentInChildren<MeteorBowShock>(includeInactive: true);
        if (tplBowShock != null) tplBowShock.RestoreParentSmokeLod();

        Vector3 curTplScale = template.localScale;
        Vector3 cleanScale = MeteorBaseScale(template);
        Transform tplRock = FindMeteorRockChild(template);
        Quaternion curRockRot = tplRock != null ? tplRock.localRotation : Quaternion.identity;
        Quaternion cleanRockRot = (hasAppliedMeteorState && ReferenceEquals(tplRock, appliedRockVisual))
            ? savedRockLocalRot
            : curRockRot;

        template.localScale = cleanScale;
        if (tplRock != null) tplRock.localRotation = cleanRockRot;

        Transform rainSmokeSource = rainPoolCount > 0 ? rainPoolSmokeSource : null;
        if (rainSmokeSource == template || (rainSmokeSource != null && !rainSmokeSource.TryGetComponent<ParticleSystem>(out _))) rainSmokeSource = null;
        if (rainPoolCount > 0 && rainSmokeSource == null) rainSmokeSource = template.Find("Prefab_Smoke_Normal_Based_Lit_2");
        if (rainSmokeSource != null) trailSource = rainSmokeSource.GetComponent<ParticleSystem>();
        int smokeChildIndex = rainSmokeSource != null && rainSmokeSource.parent == template ? rainSmokeSource.GetSiblingIndex() : -1;

        try
        {
            while (swarmSlots.Count < desiredCount)
            {
                int offset = swarmSlots.Count - rainPoolFirstSlot;
                bool isRainSlot = rainPoolCount > 0 && offset >= 0;
                int layer = offset < rainPoolNear ? 0 : offset < rainPoolNear + rainPoolMid ? 1 : 2;
                bool shockOnly = isRainSlot && layer > 0 && tplBowShock != null && tplBowShock.transform != template;
                // 中远景复用轻量激波，中景另挂烟尾。
                GameObject cloneGo = Instantiate(shockOnly ? tplBowShock.gameObject : template.gameObject,swarmPoolRoot.transform);
                cloneGo.name = $"YHSmoke_Swarm_{swarmSlots.Count:00}";
                cloneGo.SetActive(false);
                SetHideFlagsRecursive(cloneGo, HideFlags.HideAndDontSave);

                Transform cloneTf = cloneGo.transform;
                if (isRainSlot && !shockOnly && smokeChildIndex >= 0) cloneTf.GetChild(smokeChildIndex).gameObject.SetActive(false);
                Transform cloneRock = shockOnly ? null : FindMeteorRockChild(cloneTf);
                SwarmSlot slot = new SwarmSlot
                {
                    root = cloneTf,
                    rockVisual = cloneRock,
                    savedRockLocalRot = cloneRock != null ? cloneRock.localRotation : Quaternion.identity,
                    baseScale = cleanScale,
                    particles = cloneTf.GetComponentsInChildren<ParticleSystem>(includeInactive: true),
                    particlesRefreshedAfterEnable = false,
                    bowShock = cloneTf.GetComponentInChildren<MeteorBowShock>(includeInactive: true),
                    fragments = cloneTf.GetComponentInChildren<MeteorSecondaryFragments>(includeInactive: true)
                };
                if (isRainSlot && layer < 2)
                    slot.bodyRenderers = Array.FindAll(cloneTf.GetComponentsInChildren<Renderer>(true),r => !(r is ParticleSystemRenderer));
                if (isRainSlot && layer == 0)
                {
                    if (rainForeground == null)
                    {
                        rainForeground = new GameObject("RainForeground") { hideFlags = HideFlags.HideAndDontSave }.transform;
                        rainForeground.SetParent(swarmPoolRoot.transform,false);
                    }
                    cloneTf.SetParent(rainForeground,false);
                }
                else if (isRainSlot)
                {
                    ref Transform group = ref (layer == 1 ? ref rainMid : ref rainFar);
                    if (group == null)
                    {
                        group = new GameObject(layer == 1 ? "RainMid" : "RainFar") { hideFlags = HideFlags.HideAndDontSave }.transform;
                        group.SetParent(swarmPoolRoot.transform,false);
                    }
                    cloneTf.SetParent(group,false);
                    if (shockOnly) slot.bowShock.useRainPathSpeed = true;
                }
                if (isRainSlot) ConfigureStage2RainSlot(slot,layer);
                swarmSlots.Add(slot);
            }
        }
        finally
        {
            template.localScale = curTplScale;
            if (tplRock != null) tplRock.localRotation = curRockRot;
            if (tplBowShock != null && template.gameObject.activeInHierarchy)
            {
                tplBowShock.RefreshLodNow();
            }
        }
    }

    public void SyncUnifiedLodThresholds(float lod1Dist, float lod2Dist, float cullDist, bool syncSmokeLod, float smokeLod1Scale, float smokeLod2Scale)
    {
        Transform tpl = ResolveSwarmTemplate();
        MeteorBowShock tplBs = tpl != null ? tpl.GetComponentInChildren<MeteorBowShock>(includeInactive: true) : null;
        if (tplBs != null)
        {
            tplBs.lod1Distance = lod1Dist;
            tplBs.lod2Distance = lod2Dist;
            tplBs.cullDistance = cullDist;
            tplBs.syncParentSmokeLod = syncSmokeLod;
            tplBs.smokeLod1EmissionScale = smokeLod1Scale;
            tplBs.smokeLod2EmissionScale = smokeLod2Scale;
            tplBs.RefreshLodNow();
        }
        MeteorSecondaryFragments tplFrag = tpl != null ? tpl.GetComponentInChildren<MeteorSecondaryFragments>(includeInactive: true) : null;
        if (tplFrag != null) tplFrag.RefreshLodNow();

        for (int i = 0; i < rainPoolFirstSlot; i++)
        {
            SwarmSlot slot = swarmSlots[i];
            if (slot == null) continue;
            if (slot.bowShock != null)
            {
                slot.bowShock.lod1Distance = lod1Dist;
                slot.bowShock.lod2Distance = lod2Dist;
                slot.bowShock.cullDistance = cullDist;
                slot.bowShock.syncParentSmokeLod = syncSmokeLod;
                slot.bowShock.smokeLod1EmissionScale = smokeLod1Scale;
                slot.bowShock.smokeLod2EmissionScale = smokeLod2Scale;
                if (slot.root != null && slot.root.gameObject.activeInHierarchy)
                {
                    slot.bowShock.RefreshLodNow();
                }
            }
            if (slot.fragments != null && slot.root != null && slot.root.gameObject.activeInHierarchy)
            {
                slot.fragments.RefreshLodNow();
            }
        }
    }

    private void AccumulateLodStat(ref SwarmLodStats stats, MeteorBowShock bs)
    {
        stats.totalActive++;
        int tier = bs != null ? bs.CurrentLodLevel : 0;
        if (tier <= 0) stats.lod0Count++;
        else if (tier == 1) stats.lod1Count++;
        else if (tier == 2) stats.lod2Count++;
        else stats.culledCount++;
    }

    private int GetSwarmCount()
    {
        if (meteorSwarm == null || !meteorSwarm.enabled || (!Application.isPlaying && (!previewInEditMode || !meteorSwarm.previewInEditMode))) return 0;
        return Mathf.Clamp(meteorSwarm.meteorCount,1,24);
    }

    private int GetStage2RainCount(out bool rain,out bool impacts)
    {
        var track = Stage2Rain;
        rain = impacts = false;
        if (cameraCutPullback == null || !cameraCutPullback.enabled) return 0;
        bool playing = Application.isPlaying;
        if (!playing && !previewInEditMode) return 0;
        rain = track.enabled && (playing || track.previewInEditMode);
        impacts = track.impact.enabled && (playing || track.impactPreview) && track.ImpactCount > 0;
        if (!rain && !impacts) return 0;
        return track.Total;
    }

    private bool TryGetRainBasis(out FixedCameraBasis basis, out FixedCameraBasis startBasis)
    {
        basis = startBasis = default;
        if (!TryGetCutPullbackControlPoints(out Camera camera,out rainCameraStart,out rainCameraControl,out rainCameraEnd,out Quaternion startRot,out Quaternion rotation,out float startFov)) return false;
        basis = new FixedCameraBasis
        {
            origin = rainCameraEnd, forward = rotation * Vector3.forward, right = rotation * Vector3.right, up = rotation * Vector3.up,
            tanHalfFov = Mathf.Tan(cameraCutPullback.targetFov * 0.5f * Mathf.Deg2Rad), aspect = Mathf.Max(0.1f,camera.aspect), ortho = camera.orthographic,
            orthoSize = camera.orthographicSize, hasCamera = true
        };
        startBasis = basis;
        startBasis.origin = rainCameraStart;
        startBasis.forward = startRot * Vector3.forward;
        startBasis.right = startRot * Vector3.right;
        startBasis.up = startRot * Vector3.up;
        startBasis.tanHalfFov = Mathf.Tan(startFov * 0.5f * Mathf.Deg2Rad);
        return true;
    }

    // 直接跳至第三镜时仅复用近、中景轨迹数据，不创建陨石、爆炸材质或粒子。
    private readonly List<SwarmSlot> groundPaths = new List<SwarmSlot>();
    private const float RainShellLength = 17f;

    private static float RainShellExtent(MeteorBowShock shock, bool templateHasShell, float radius, Vector3 size)
    {
        if (!shock && !templateHasShell) return 0f;
        float length = shock ? shock.shellLength : RainShellLength;
        return length * size.z * 1.32f + (shock ? shock.outerRadius : radius) * size.x * 1.5f;
    }

    private void PrepareStage2Rain(FixedCameraBasis basis,FixedCameraBasis startBasis,int firstSlot,float start,float end,float impactStart,float impactEnd, Transform groundOnly = null)
    {
        bool previewGround = groundOnly != null;
        var slots = previewGround ? groundPaths : swarmSlots;
        var track = Stage2Rain;
        Stage2RainSettings rain = track.settings;
        Span<float> parentRatios = stackalloc float[previewGround ? rain.near.count : 0];
        bool hasShell = false;
        Vector3 baseScale = Vector3.one;
        if (previewGround)
        {
            var template = track.templateOverride ? track.templateOverride : ResolveYHSmokeRoot();
            if (template)
            {
                baseScale = MeteorBaseScale(template);
                hasShell = template.GetComponentInChildren<MeteorBowShock>(true) != null;
            }
            while (slots.Count < rain.near.count + rain.mid.count) slots.Add(new SwarmSlot());
        }
        else
        {
            HideAllSwarmSlots();
            foreach (var pool in rainTrails) pool.capacity = 0;
        }
        int closeCount = Mathf.Clamp(rain.closeCount,0,rain.near.count), selected = 0;
        int margin = Mathf.Min(rain.near.count / 4,(rain.near.count - closeCount) / 2);
        float masterBrightness = Mathf.Max(0f,track.masterBrightness);
        if (!previewGround)
        {
            if (rainForeground != null) rainForeground.localScale = Vector3.one * rain.foregroundScale;
            if (closeCount > 0 && rainClose == null)
            {
                rainClose = new GameObject("RainClose") { hideFlags = HideFlags.HideAndDontSave }.transform;
                rainClose.SetParent(rainForeground,false);
            }
            if (rainClose != null) rainClose.localScale = Vector3.one * rain.closeRatio;
            foreach (Material mat in rainSmokeMaterials.Values)
            {
                if (mat.HasProperty(FireAgeScaleId)) mat.SetFloat(FireAgeScaleId,3f / rain.fireDuration);
                if (mat.HasProperty(RainBrightnessId)) mat.SetFloat(RainBrightnessId,masterBrightness);
            }
        }
        var cfg = track.impact;
        // 砸地槽位固定保留，静音砸地轨时不把这些陨石变成背景雨。
        int nearHits = Mathf.Clamp(cfg.nearCount,0,rain.near.count);
        int midHits = Mathf.Clamp(cfg.midCount,0,rain.mid.count);
        var meteor = !basis.ortho && giantMeteor != null && giantMeteor.enabled && giantMeteor.stage2OverrideEnabled ? ResolveGiantMeteor() : null;
        float giantDepth = meteor != null ? meteor.placementDistance : 0f;
        float horizon = basis.ortho ? 0f : Mathf.Clamp01(0.5f - basis.forward.y / Mathf.Max(0.001f,2f * basis.up.y * basis.tanHalfFov));
        float midExtent = 0f, nearExtent = 0f;
        int midSlow = 0, midSelected = 0;
        static int ImpactColumn(int j,int columns,int hits) => (2 * j + 1) * columns / (2 * hits);
        static float EdgeWeight(float x) => Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(0.18f,1f,Mathf.Abs(x)));
        int slotIndex = firstSlot, seed = rain.seed;
        Vector3 groundForward = Vector3.ProjectOnPlane(basis.forward,Vector3.up).normalized;
        Vector3 groundRight = Vector3.Cross(Vector3.up,groundForward);
        for (int layer = 0; layer < (previewGround ? 2 : 3); layer++)
        {
            RainLayer settings = layer == 0 ? rain.near : layer == 1 ? rain.mid : rain.far;
            int layerCount = settings.count;
            Vector2 depthRange = settings.depth;
            float top = settings.top, bottom = settings.bottom, scale = settings.scale;
            float halfWidth = layer == 2 ? rain.halfWidth * 1.25f : rain.halfWidth;
            for (int column = 0; column < layerCount; column++,slotIndex++)
            {
                int index = column < (9 << layer) ? (12 + 9 * ((1 << layer) - 1)) + column : 100 + layer * 100 + column; // 固定各层随机序列，保留原构图
                SwarmSlot slot = slots[slotIndex];
                if (previewGround)
                {
                    slot.baseScale = baseScale;
                    slot.isImpact = false;
                }
                float fraction = closeCount > 1 ? (float)selected / (closeCount - 1) : 0.5f;
                bool close = layer == 0 && selected < closeCount && column == Mathf.RoundToInt(Mathf.Lerp(margin,layerCount - 1 - margin,fraction));
                if (close) selected++;
                bool midImpact = layer == 1 && midSelected < midHits && column == ImpactColumn(midSelected,layerCount,midHits);
                if (midImpact) midSelected++;
                bool slowMid = layer == 1 && !midImpact;
                bool backMid = slowMid && (midSlow & 1) == 0; // 非落地中景前后交错，后排只保留激波
                if (slowMid) midSlow++;
                float widthScale = layer == 2 ? 0.35f * rain.rainWidthScale : slowMid ? 0.64f * rain.rainWidthScale : midImpact ? 0.80f : 1f;
                Vector4 tint = layer == 2 ? new Vector4(0.42f * rain.farTintBrightness,0.24f * rain.farTintBrightness,0.13f * rain.farTintBrightness,0.48f) : slowMid ? new Vector4(0.65f,0.49f,0.31f,0.72f) : midImpact ? new Vector4(0.90f,0.82f,0.76f,0.90f) : Vector4.one;
                if (!previewGround && layer < 2)
                {
                    Transform parent = backMid ? swarmPoolRoot.transform : layer == 1 ? rainMid : close ? rainClose : rainForeground;
                    if (slot.root.parent != parent)
                    {
                        slot.root.SetParent(parent,false);
                        SetRainParticleSpace(slot,false);
                    }
                    if (slot.isImpact)
                    {
                        SetImpactHidden(slot,false);
                        slot.isImpact = false;
                    }
                }
                if (slot.bowShock != null)
                {
                    bool detailedMid = layer == 1 && !rain.simpleMidRain;
                    slot.bowShock.rainTint = new Vector4(tint.x * masterBrightness,tint.y * masterBrightness,tint.z * masterBrightness,tint.w);
                    slot.bowShock.detailedMidRain = detailedMid;
                    slot.bowShock.outerRadius = detailedMid ? settings.radius * 1.25f : settings.radius;
                    slot.bowShock.editDynamicStrength = -1f;
                    if (!Application.isPlaying && !Mathf.Approximately(rain.brightness,1f))
                    {
                        var renderer = slot.bowShock.GetComponent<MeshRenderer>();
                        if (renderer != null && renderer.sharedMaterial != null) slot.bowShock.editDynamicStrength = renderer.sharedMaterial.GetFloat("_DynamicStrength") * rain.brightness;
                    }
                    slot.bowShock.maxSpeedStrength = 0.95f * rain.brightness;
                    slot.bowShock.idleStrength = 0.52f * rain.brightness;
                }
                if (layer == 0 && slot.fragments != null)
                {
                    slot.fragments.gameObject.SetActive(rain.fragments);
                    slot.fragments.rainLife = rain.fragmentLife;
                    slot.fragments.rainSpeed = rain.fragmentSpeed;
                    slot.fragments.rainNoise = rain.fragmentNoise;
                    slot.fragments.rainTrail = rain.fragmentTrail;
                    slot.particlesRefreshedAfterEnable = false;
                }
                float cell = (column + Mathf.Lerp(0.12f,0.88f,SwarmHash01(seed,index,0))) / layerCount;
                // 相邻几颗共享一部分偏移，保留两端覆盖，中间形成疏密变化。
                float group = SwarmHash01(seed + layer,column / 3,9) * 2f - 1f;
                float offset = group * 0.85f + (SwarmHash01(seed,index,10) - 0.5f) * 0.9f;
                if (column > 0 && column < layerCount - 1) cell = Mathf.Clamp01(cell + rain.scatter * offset / layerCount);
                float x = Mathf.Lerp(0.5f - halfWidth,0.5f + halfWidth,cell); // 给视野扩到 90° 和相机后拉留出两侧余量
                float depth = Mathf.Lerp(depthRange.x,depthRange.y,SwarmHash01(seed,index,1));
                float drift = (x - 0.5f) * (top - bottom) * Mathf.Lerp(0.12f,0.24f,SwarmHash01(seed,index,3));
                float phase = rain.scatter * (SwarmHash01(seed,index,11) * 2f - 1f);
                float heightSample = SwarmHash01(seed,index,2);
                float fromY = top + phase * 0.12f + rain.heightJitter * Mathf.Lerp(-0.11f,0.11f,heightSample);
                float toY = bottom + phase * 0.11f + rain.heightJitter * Mathf.Lerp(-0.13f,0.15f,SwarmHash01(seed,index,7));
                if (layer == 2 && !basis.ortho)
                {
                    depth = Mathf.Max(depth,giantDepth * 1.45f);
                    toY = horizon + Mathf.Clamp((toY - horizon) * 0.04f,0.006f,0.03f);
                    fromY = Mathf.Max(toY + 0.12f,top * 0.73f - rain.heightJitter * 0.275f * heightSample);
                }
                else toY = Mathf.Min(fromY - 0.12f,toY);
                Vector3 cutPosition = startBasis.ProjectViewportPoint(depth,new Vector2(x,fromY),true,Vector2.zero);
                slot.rainTo = basis.ProjectViewportPoint(depth,new Vector2(x + drift,toY),true,Vector2.zero);
                if (layer == 0)
                {
                    // 每颗只取一次地面偏移，起终点同步移动，保留原来的飞行节奏。
                    float dx = (SwarmHash01(seed,index,13) * 2f - 1f) * rain.nearXZJitter.x * depth;
                    float dz = (SwarmHash01(seed,index,17) * 2f - 1f) * rain.nearXZJitter.y * depth;
                    Vector3 shift = groundRight * dx + groundForward * dz;
                    cutPosition += shift;
                    slot.rainTo += shift;
                    depth += Vector3.Dot(shift,basis.forward); // 用平移后的终点深度校正外倾角
                }
                // 把起点投到拉镜结束时的终点深度平面，按画面中的实际落差限制外倾。
                Vector3 viewOffset = cutPosition - basis.origin;
                if (!basis.ortho) viewOffset *= depth / Mathf.Max(Vector3.Dot(viewOffset,basis.forward),0.01f);
                Vector3 travel = slot.rainTo - (basis.origin + viewOffset);
                float halfHeight = basis.ortho ? basis.orthoSize : depth * basis.tanHalfFov;
                float side = Vector3.Dot(viewOffset,basis.right) / Mathf.Max(halfHeight * basis.aspect,0.001f);
                float tilt = rain.maxTilt * EdgeWeight(side);
                float maxDrift = Mathf.Max(0f,-Vector3.Dot(travel,basis.up)) * Mathf.Tan(tilt * Mathf.Deg2Rad);
                float lateral = Vector3.Dot(travel,basis.right);
                slot.rainTo += basis.right * (Mathf.Sign(side) * Mathf.Clamp(lateral * Mathf.Sign(side),0f,maxDrift) - lateral);
                Vector3 size = slot.baseScale * (scale * Mathf.Lerp(rain.sizeRange.x,rain.sizeRange.y,SwarmHash01(seed,index,5)));
                size.z *= settings.stretch * (1f + rain.scatter * Mathf.Lerp(-0.32f,0.32f,SwarmHash01(seed,index,12)));
                if (layer == 1) // 砸地仍按原中景轨迹计算前景缩放
                {
                    float pathRadius = Mathf.Max(Vector3.Distance(cutPosition,startBasis.origin),Vector3.Distance(slot.rainTo,startBasis.origin));
                    float shell = RainShellExtent(slot.bowShock, hasShell, rain.simpleMidRain ? settings.radius : settings.radius * 1.25f, size);
                    midExtent = Mathf.Max(midExtent,pathRadius + shell);
                }
                if (slowMid || layer == 2)
                {
                    size.x *= widthScale;
                    size.y *= widthScale;
                    if (slowMid && !basis.ortho)
                    {
                        float z = backMid ? Mathf.Max(depth,giantDepth + depth * 0.24f) : depth;
                        // 沿视线改深度，纵向只收紧到地平线附近，保留原本横向分布。
                        float startY = Mathf.Lerp(horizon,fromY,0.86f);
                        float endY = Mathf.Max(horizon + 0.006f,Mathf.Lerp(horizon,toY,0.54f));
                        startY = Mathf.Max(startY,endY + 0.12f);
                        cutPosition = startBasis.ProjectViewportPoint(z,new Vector2(x,startY),true,Vector2.zero);
                        slot.rainTo = basis.origin + (slot.rainTo - basis.origin) * (z / depth) + basis.up * ((endY - toY) * 2f * z * basis.tanHalfFov);
                    }
                }
                if (layer < 2) slot.rainCutPosition = cutPosition;
                float lead = Mathf.Lerp(rain.lead.x,rain.lead.y,SwarmHash01(seed,index,4));
                slot.rainStartTime = start - lead;
                slot.rainEndTime = end;
                slot.rainInitialSpeed = Mathf.Lerp(rain.initialSpeed.x,rain.initialSpeed.y,SwarmHash01(seed,index,8));
                slot.rainInitialSpeed = Mathf.Clamp(slot.rainInitialSpeed - phase * 0.45f,0.05f,1.9f);
                float cutU = lead / (end - start + lead);
                float cutProgress = cutU * Mathf.Lerp(slot.rainInitialSpeed,1f,cutU);
                slot.rainFrom = Vector3.LerpUnclamped(slot.rainTo,cutPosition,1f / (1f - cutProgress)); // 反推切镜前的轨迹，首帧火头落在指定位置
                if (layer == 0 && meteor != null)
                {
                    float path = Mathf.Max(Vector3.Distance(slot.rainFrom,startBasis.origin),Vector3.Distance(slot.rainTo,startBasis.origin));
                    float shell = RainShellExtent(slot.bowShock, hasShell, settings.radius, size);
                    nearExtent = Mathf.Max(nearExtent,path + shell);
                }
                if (previewGround)
                {
                    if (layer == 0) parentRatios[column] = close ? rain.closeRatio : 1f;
                    continue;
                }
                slot.root.rotation = Quaternion.LookRotation(slot.rainFrom - slot.rainTo,basis.forward); // 局部 -Z 指向飞行方向
                slot.root.localScale = close ? size / rain.closeRatio : size; // 抵消父级缩放，保留实际尺寸
                slot.drawTrail = trailSource != null && (layer == 0 || (layer == 1 && rain.midSmoke && !backMid));
                slot.trailMid = layer == 1 ? (midImpact ? 0.55f : 1f) : 0f;
                if (slot.drawTrail)
                {
                    slot.smokeWidth = layer == 0 ? rain.smokeWidth : rain.midSmokeWidth * widthScale;
                    slot.smokeSeed = seed ^ index;
                }
            }
        }
        float foregroundScale = rain.foregroundScale, midScale = 1f;
        if (meteor != null)
        {
            float angle = Mathf.Clamp(giantMeteor.stage2AngularRadiusDeg * (1f + Mathf.Max(0f,giantMeteor.stage2ScaleGrowth)),8f,66f);
            float clearance = giantDepth * (1f - Mathf.Sin(angle * Mathf.Deg2Rad));
            float cameraTravel = Mathf.Max(Vector3.Distance(rainCameraStart,rainCameraControl),Vector3.Distance(rainCameraStart,rainCameraEnd));
            midScale = Mathf.Min(1f,0.8f * clearance / Mathf.Max(1f,midExtent + cameraTravel));
            foregroundScale = Mathf.Min(foregroundScale,0.8f * clearance / Mathf.Max(1f,nearExtent + cameraTravel));
        }
        if (!previewGround && rainMid != null) rainMid.localScale = Vector3.one * midScale;
        //--------------------沿原轨迹砸地--------------------
        impactPlane = previewGround ? groundOnly : nearHits + midHits > 0 ? ResolveStage2ImpactGround() : null;
        preparedGroundY = impactPlane != null ? impactPlane.position.y : 0f;
        if (!previewGround && nearHits + midHits > 0 && rainImpactGroup == null)
        {
            rainImpactGroup = new GameObject("RainImpactGroup") { hideFlags = HideFlags.HideAndDontSave }.transform;
            rainImpactGroup.SetParent(swarmPoolRoot.transform,false);
        }
        float first = impactStart + Mathf.Max(0f,cfg.startOffset);
        if (!previewGround && nearHits + midHits > 0 && cfg.burstEnabled && cfg.burstFireEnabled) PrepareBurstFire();
        float burstLead = cfg.burstEnabled ? 0.06f + (cfg.burstFireEnabled ? cfg.burstDuration * BurstFireDelay : 0f) : 0f;
        bool fillImpactClip = cfg.spawnDuration <= 0.001f;
        float spawnSpan = fillImpactClip ? Mathf.Max(0f,impactEnd - first) : cfg.spawnDuration;
        float minFall = Mathf.Max(0.05f,cfg.fallDurationRange.x);
        bool stagger = cfg.midImpactLead > 0f && midHits > 0;
        float cut = impactStart;
        float latest = Mathf.Max(cut,impactEnd - minFall - burstLead);
        float reserve = Mathf.Min((latest - cut) * 0.5f,Mathf.Max(minFall,cfg.fallDurationRange.y)); // 极大提前量也给同层陨石留出错峰时间
        float midLead = Mathf.Clamp(cfg.midImpactLead,0f,latest - cut - reserve);
        float midFirst = Mathf.Clamp(first - midLead,cut,latest - midLead);
        nearImpactOrder.Clear();
        Span<int> midOrder = stackalloc int[midHits];
        int midPlaced = 0;
        for (int layer = 0; layer < 2; layer++)
        {
            int hits = layer == 0 ? nearHits : midHits;
            float layerFirst = layer == 0 ? midFirst + midLead : midFirst;
            float layerLast = latest - (layer == 1 && nearHits > 0 ? midLead : 0f);
            int columns = layer == 0 ? rain.near.count : rain.mid.count;
            Span<int> shuffled = stackalloc int[hits];
            for (int k = 0; k < hits; k++) shuffled[k] = k;
            for (int k = hits - 1; k > 0; k--)
            {
                int pick = Mathf.Min(k,(int)(SwarmHash01(seed,layer * 100 + k,20) * (k + 1))); // 哈希可取到 1
                int temp = shuffled[k];
                shuffled[k] = shuffled[pick];
                shuffled[pick] = temp;
            }
            for (int j = 0; j < hits; j++)
            {
                int column = ImpactColumn(j,columns,hits);
                int index = layer == 0 ? column : rain.near.count + column;
                SwarmSlot slot = slots[firstSlot + index];
                int order = shuffled[j];
                float phase = (order + SwarmHash01(seed,index,21) * 0.8f) / hits;
                float duration = Mathf.Lerp(minFall,Mathf.Max(minFall,cfg.fallDurationRange.y),SwarmHash01(seed,index,22));
                if (stagger)
                {
                    if (order == 0) { phase = 0f; duration = minFall; } // 两层首颗下落时长一致，随机时长不会抵消先后差
                    else if (fillImpactClip && order == hits - 1) phase = 1f;
                    float available = Mathf.Max(0f,layerLast - layerFirst);
                    duration = Mathf.Min(duration,minFall + available);
                    float span = Mathf.Max(0f,available - (duration - minFall));
                    slot.rainStartTime = layerFirst + phase * (fillImpactClip ? span : Mathf.Min(span,spawnSpan));
                    slot.rainEndTime = slot.rainStartTime + duration;
                }
                else if (fillImpactClip)
                {
                    duration = Mathf.Min(duration,spawnSpan);
                    if (order == 0 && (layer == 0 || nearHits == 0)) phase = 0f;
                    else if (order == hits - 1 && (layer == 1 || midHits == 0)) phase = 1f;
                    float lastHit = impactEnd - Mathf.Clamp(spawnSpan - duration,0f,burstLead);
                    slot.rainStartTime = Mathf.Lerp(first,lastHit - duration,phase);
                    slot.rainEndTime = Mathf.Min(lastHit,slot.rainStartTime + duration);
                }
                else
                {
                    slot.rainStartTime = first + phase * spawnSpan;
                    slot.rainEndTime = slot.rainStartTime + duration;
                }
                slot.impactHoldEndTime = Mathf.Min(impactEnd,slot.rainEndTime + Mathf.Max(cfg.trailFadeHold,0.08f));
                slot.rainInitialSpeed = 1f;
                slot.isImpact = true;
                float parentScale = previewGround ? (layer == 0 ? foregroundScale * parentRatios[column] : midScale) : slot.root.parent.lossyScale.x;
                float scale = parentScale * (layer == 0 ? Mathf.Max(0.05f,cfg.nearDistanceRatio) : 1f);
                Vector3 cameraPos = RainCameraPosition(slot.rainStartTime);
                Vector3 worldCut = cameraPos + (slot.rainCutPosition - cameraPos) * scale;
                Vector3 spanVec = (slot.rainTo - slot.rainCutPosition) * scale;
                Vector3 dir = spanVec.normalized;
                if (dir.y > -0.15f)
                {
                    dir.y = -0.15f;
                    dir.Normalize();
                }
                slot.rainFrom = worldCut - spanVec * Mathf.Lerp(1.3f,1.55f,SwarmHash01(seed,index,23));
                slot.impactGroundY = preparedGroundY;
                float toGround = (preparedGroundY - slot.rainFrom.y) / dir.y;
                slot.rainTo = slot.rainFrom + dir * Mathf.Max(toGround,5f);
                slot.rainTo.y = preparedGroundY;
                slot.closeFaceParams = Vector4.zero;
                slot.burstScale = 0f;
                if (layer == 0 && cfg.burstEnabled && cfg.closeFaceBurstCount > 0)
                {
                    int rank = nearImpactOrder.Count;
                    while (rank > 0 && slots[firstSlot + nearImpactOrder[rank - 1]].rainEndTime > slot.rainEndTime) rank--;
                    nearImpactOrder.Insert(rank,index);
                }
                if (!previewGround)
                {
                    slot.root.SetParent(rainImpactGroup,false);
                    slot.root.localScale *= scale;
                    SetRainParticleSpace(slot,true);
                }
                if (layer == 1)
                {
                    // 深度顺序独立于发车顺序，每个距离段只放一颗。
                    float key = SwarmHash01(seed,index,30);
                    int rank = midPlaced++;
                    while (rank > 0 && SwarmHash01(seed,midOrder[rank - 1],30) > key)
                    {
                        midOrder[rank] = midOrder[rank - 1];
                        rank--;
                    }
                    midOrder[rank] = index;
                }
            }
        }
        //--------------------中景砸地纵深--------------------
        float minD = Mathf.Clamp(cfg.midDistanceRange.x,20f,440f);
        float maxD = Mathf.Clamp(cfg.midDistanceRange.y,minD + 10f,450f);
        for (int band = 0; band < midPlaced; band++)
        {
            int index = midOrder[band], column = index - rain.near.count;
            SwarmSlot slot = slots[firstSlot + index];
            float distT = (band + SwarmHash01(seed,index,31) * 0.85f + 0.075f) / midPlaced;
            float distance = Mathf.Lerp(minD,maxD,Mathf.Pow(distT,0.9f));
            float cell = (column + 0.5f) / rain.mid.count + (SwarmHash01(seed,index,32) - 0.5f) * 0.6f / midPlaced;
            float screenX = Mathf.Lerp(-1.08f,1.08f,cell);
            Vector3 hitCamPos = RainCameraPosition(slot.rainEndTime);
            float origDist = Vector3.ProjectOnPlane(slot.rainTo - hitCamPos,Vector3.up).magnitude;
            Vector3 center = hitCamPos + groundForward * distance;
            center.y = preparedGroundY;
            float depth = Mathf.Max(1f,Vector3.Dot(center - hitCamPos,basis.forward));
            float halfW = (basis.ortho ? basis.orthoSize : depth * basis.tanHalfFov) * basis.aspect;
            slot.rainTo = center + groundRight * (screenX * halfW);
            if (!previewGround) slot.root.localScale *= Mathf.Clamp(Mathf.Sqrt(distance / Mathf.Max(origDist,10f)),1f,1.85f);
        }
        //--------------------按撞地时间由远及近推进--------------------
        int nearCount = nearImpactOrder.Count;
        int faceCount = Mathf.Clamp(cfg.closeFaceBurstCount,0,Mathf.Min(4,nearCount));
        if (faceCount > 0)
        {
            float minDist = Mathf.Clamp(cfg.closeFaceDistance,2.5f,25f);
            float startDist = 0f;
            foreach (int index in nearImpactOrder)
            {
                SwarmSlot slot = slots[firstSlot + index];
                Vector3 delta = slot.rainTo - RainCameraPosition(slot.rainEndTime);
                startDist += Vector3.ProjectOnPlane(delta,Vector3.up).magnitude;
            }
            // 前段允许轻微远近起伏，贴脸段沿原距离曲线推进。
            startDist = Mathf.Clamp(startDist / nearCount,Mathf.Max(30f,minDist * 1.5f),50f);
            float prevLateral = 0f;
            for (int rank = 0; rank < nearCount; rank++)
            {
                int index = nearImpactOrder[rank];
                SwarmSlot slot = slots[firstSlot + index];
                float p = nearCount == 1 ? 1f : (float)rank / (nearCount - 1);
                float pull = Mathf.Pow(p,1.6f);
                float baseDistance = startDist * Mathf.Pow(minDist / startDist,pull);
                float distance = rank < nearCount - faceCount ? baseDistance * Mathf.Lerp(0.92f,1.08f,SwarmHash01(seed,index,27)) : baseDistance;
                float maxLat = Mathf.Lerp(0.95f,0.45f,p);
                float lateral = Mathf.Lerp(-maxLat,maxLat,SwarmHash01(seed,index,28));
                if (rank > 0 && Mathf.Abs(lateral - prevLateral) < 0.16f)
                {
                    float push = SwarmHash01(seed,index,29) < 0.5f ? -0.16f : 0.16f;
                    if (Mathf.Abs(prevLateral + push) > maxLat) push = -push;
                    lateral = prevLateral + push;
                }
                prevLateral = lateral;
                float side = distance * lateral;
                slot.burstScale = Mathf.Lerp(1f,Mathf.Clamp(cfg.closeFaceRadiusScale,1f,3.5f),pull);
                if (rank >= nearCount - faceCount)
                {
                    int fromEnd = nearCount - rank;
                    var face = fromEnd == 1 ? cfg.lastFace : fromEnd == 2 ? cfg.penultimateFace : CloseFaceSettings.Default;
                    distance = Mathf.Max(0.5f,distance + face.forwardOffset);
                    side += face.sideOffset;
                    slot.burstScale *= face.radiusScale;
                    slot.closeFaceParams = new Vector4(1f,face.glow,face.triggerRatio,face.fadeStart);
                }
                Vector3 target = RainCameraPosition(slot.rainEndTime) + groundForward * distance + groundRight * side;
                target.y = preparedGroundY;
                slot.fireRadius = cfg.burstRadius * Mathf.Min(1f,distance / startDist);
                slot.rainTo = target;
            }
        }
        for (int i = 0; i < rain.near.count + rain.mid.count; i++)
        {
            SwarmSlot slot = slots[firstSlot + i];
            if (slot.isImpact && cfg.burstEnabled)
            {
                float size = cfg.burstRadius * slot.burstScale;
                if (slot.burstScale <= 0f)
                {
                    Vector3 hitOffset = slot.rainTo - RainCameraPosition(slot.rainEndTime);
                    float distanceScale = i >= rain.near.count
                        ? Mathf.Lerp(1.05f,Mathf.Max(1f,cfg.midFarScale),Mathf.InverseLerp(minD,maxD,Vector3.Dot(hitOffset,groundForward)))
                        : Mathf.Lerp(1f,1.35f,Mathf.InverseLerp(15f,100f,hitOffset.magnitude));
                    size = cfg.burstRadius * Mathf.Lerp(0.9f,1.18f,SwarmHash01(seed,i,24)) * distanceScale;
                }
                slot.ridgeSize = size;
                slot.burstSeed = SwarmHash01(seed, i, 25);
            }
        }
        if (previewGround)
        {
            PrepareGroundWaves(groundOnly, groundForward, slots, firstSlot, null);
            return;
        }
        // 轨迹和父级缩放确定后，在粒子模拟空间中计算烟尾间距。
        for (int i = 0; i < rain.near.count + rain.mid.count; i++)
        {
            SwarmSlot slot = swarmSlots[firstSlot + i];
            if (slot.isImpact)
            {
                Vector3 hitCamPos = RainCameraPosition(slot.rainEndTime);
                Vector3 toTarget = slot.rainTo - hitCamPos;
                float hitDepth = Mathf.Max(Vector3.Dot(toTarget,basis.forward),1f);
                float halfW = (basis.ortho ? basis.orthoSize : hitDepth * basis.tanHalfFov) * basis.aspect;
                float hitX = Vector3.Dot(toTarget,basis.right);
                float screenX = Mathf.Clamp(hitX / Mathf.Max(halfW,0.001f),-1.25f,1.25f);
                float tiltRad = rain.maxTilt * EdgeWeight(screenX) * Mathf.Deg2Rad;
                float minLen = (basis.ortho ? basis.orthoSize * 2.4f : hitDepth * basis.tanHalfFov * 2.6f) + 12f;
                float pathLen = Mathf.Max(Vector3.Distance(slot.rainFrom,slot.rainTo),minLen);
                if (pathLen * Mathf.Sin(tiltRad) > Mathf.Abs(hitX)) tiltRad = Mathf.Asin(Mathf.Abs(hitX) / pathLen); // 长轨迹反推起点时不越过中线
                Vector3 dir = (-basis.up + basis.right * (Mathf.Sign(screenX) * Mathf.Tan(tiltRad))).normalized;
                slot.rainFrom = slot.rainTo - dir * pathLen;
                slot.root.rotation = Quaternion.LookRotation(slot.rainFrom - slot.rainTo,basis.forward);
            }
            if (slot.isImpact && cfg.burstEnabled) PrepareImpactBurst(slot, slot.ridgeSize, slot.burstSeed);
            if (!slot.drawTrail) continue;
            var main = trailSource.main;
            bool midTrail = i >= rain.near.count;
            var original = main.startSize;
            float minSize = original.mode == ParticleSystemCurveMode.TwoConstants ? Mathf.Min(original.constantMin,original.constantMax) : main.startSizeMultiplier;
            float sourceScale = Mathf.Abs(trailSource.transform.localScale.x);
            float unit = Mathf.Max(0.001f,minSize * sourceScale * Mathf.Abs(slot.root.localScale.x));
            float distance = Mathf.Max(0.01f,Vector3.Distance(slot.rainFrom,slot.rainTo));
            float effectiveWidth = slot.smokeWidth * (slot.isImpact ? cfg.trailWidthScale : 1f);
            int limit = slot.isImpact ? (midTrail ? 1592 : 1992) : (midTrail ? 1023 : 511);
            float samplesPerSize = midTrail ? (slot.isImpact ? 2.8f : 5.5f) : (slot.isImpact ? 2f : 2.2f); // 中景寿命曲线最窄约 0.59 倍，按遮罩亮部加密。
            int intervals = Mathf.Clamp(Mathf.CeilToInt(samplesPerSize * distance / Mathf.Max(0.001f,unit * effectiveWidth)),55,limit);
            float width = (midTrail || slot.isImpact) ? effectiveWidth : Mathf.Max(effectiveWidth,2.2f * distance / (intervals * unit)); // 中景达到预算上限也不加粗。
            slot.trailIntervals = intervals;
            slot.trailWidth = width * sourceScale;
            rainTrails[slot.isImpact ? 2 : midTrail ? 1 : 0].capacity += intervals + 1;
            if (slot.trailSamples == null || slot.trailSamples.Length <= intervals) slot.trailSamples = new TrailSample[intervals + 1];
            var lifetime = main.startLifetime;
            var color = main.startColor;
            float life = Mathf.Max(0.05f,(slot.rainEndTime - slot.rainStartTime) * cfg.trailLifeRatio);
            float speed = slot.rainInitialSpeed, flight = slot.rainEndTime - slot.rainStartTime;
            Vector3 right = slot.root.right, up = slot.root.up;
            for (int j = 0; j <= intervals; j++)
            {
                ref var sample = ref slot.trailSamples[j];
                float random = SwarmHash01(slot.smokeSeed,j,20);
                sample.life = slot.isImpact ? life * Mathf.Lerp(0.92f,1.08f,random) : lifetime.Evaluate(0f,random) * rain.smokeLifetime;
                sample.size = original.Evaluate(0f,SwarmHash01(slot.smokeSeed,j,21));
                sample.color = color.Evaluate(SwarmHash01(slot.smokeSeed,j,22),SwarmHash01(slot.smokeSeed,j,23));
                sample.angle = 360f * SwarmHash01(slot.smokeSeed,j,18);
                sample.offset = (j + (j > 0 && j < intervals ? (SwarmHash01(slot.smokeSeed,j,19) - 0.5f) * 0.1f : 0f)) / intervals;
                sample.seed = ((uint)(i + 1) << 16) | (uint)(SwarmHash01(slot.smokeSeed,j,24) * 65535f); // 高 16 位记录烟尾编号，低位保留随机性
                // 每颗烟固定在轨迹上的发射点，用距离进度反解出生时间，回拖时也能重现。
                float t = sample.offset;
                float emitted = slot.isImpact ? t : 2f * t / (speed + Mathf.Sqrt(speed * speed + 4f * (1f - speed) * t));
                sample.birthTime = flight * emitted;
                sample.spin = Mathf.Lerp(-95f,95f,SwarmHash01(slot.smokeSeed,j,25));
                float phase = sample.angle * Mathf.Deg2Rad;
                sample.drift = (right * Mathf.Cos(phase) + up * Mathf.Sin(phase)) * Mathf.Lerp(0.06f,0.22f,SwarmHash01(slot.smokeSeed,j,26));
            }
        }
        PrepareRainTrailPool(rainTrails[0],rainForeground,false,3f / rain.fireDuration);
        PrepareRainTrailPool(rainTrails[1],rainMid,true,3f / rain.fireDuration);
        PrepareRainTrailPool(rainTrails[2],null,false,cfg.trailFireScale);
        if (rainForeground != null) rainForeground.localScale = Vector3.one * foregroundScale; // 砸地槽位已转世界空间，保留原落点
        if (cfg.burstEnabled && burstMaterial != null)
        {
            var textures = Stage2Rain;
            burstMaterial.SetTexture("_NoiseTex",textures.impactBurstNoise != null ? textures.impactBurstNoise : Texture2D.grayTexture);
            burstMaterial.SetTexture("_ShapesTex",textures.impactBurstShapes != null ? textures.impactBurstShapes : Texture2D.blackTexture);
            burstMaterial.SetTexture("_DomeFireTex",textures.impactBurstDomeFire != null ? textures.impactBurstDomeFire : Texture2D.grayTexture);
            var style = cfg.burstStyle;
            float stretch = (style.ridgeSpread - 1.15f) / 1.85f;
            float reach = Mathf.Max(3.2f,(1.15f + 2.53f * stretch) * style.ridgeRadius * 1.1f);
            burstMaterial.SetVector("_CrackParams",new Vector4(reach,1f,0.38f,style.ridgeRadius));
            burstMaterial.SetFloat("_RidgeStretch",stretch);
            Vector4 angles = Vector4.zero;
            Matrix4x4 bends = Matrix4x4.zero;
            for (int arm = 0; arm < 4; arm++)
            {
                angles[arm] = RidgeArmAngle(arm);
                for (int step = 0; step < 4; step++) bends[arm,step] = RidgeBend(arm,step);
            }
            burstMaterial.SetVector("_RidgeArmAngles",angles);
            burstMaterial.SetMatrix("_RidgeBends",bends);
            if (ridgeMaterial != null)
            {
                ConfigureRidgeMaterial(ridgeMaterial, style, textures.impactBurstNoise);
            }
            PrepareGroundWaves(impactPlane, groundForward, swarmSlots, firstSlot, burstMaterial);
            var wave = style.wave;
            burstMaterial.SetVector("_WaveControls",new Vector4(wave.brightness,wave.rimBrightness,wave.coolStart,wave.coolEnd));
            burstMaterial.SetVector("_WaveStart",wave.waveStart);
            burstMaterial.SetVector("_WaveMiddle",wave.waveMiddle);
            burstMaterial.SetVector("_WaveEnd",wave.waveEnd);
            burstMaterial.SetVector("_WaveCore",wave.waveCore);
            burstMaterial.SetVector("_WaveSpot",wave.waveSpot);
            burstMaterial.SetVector("_WaveRimStart",wave.waveRimStart);
            burstMaterial.SetVector("_WaveRimEnd",wave.waveRimEnd);
            burstMaterial.SetVector("_BurstDome",new Vector4(style.domeHeight,style.domeOpacity,style.shellRadius,style.shellBrightness));
            burstMaterial.SetVector("_BurstFlow",new Vector4(style.warp,style.streak,style.scroll,style.dissolve));
            burstMaterial.SetVector("_BurstCrater",new Vector4(style.craterRadius,style.craterDuration,style.craterDarkness,style.craterGlow));
            burstMaterial.SetVector("_BurstRing",new Vector4(style.ringRadius,style.ringWidth,style.ringBrightness,style.ringWarp));
            burstMaterial.SetFloat("_BurstViolet",cfg.burstViolet);
            burstMaterial.SetVector("_VioletShape",style.violetShape);
            burstMaterial.SetVector("_VioletTiming",style.violetTiming);
            burstMaterial.SetVector("_BurstFlash",new Vector4(style.flashTime,style.flashStrength,textures.impactBurstShapes != null ? style.flare : 0f,style.spark));
        }
        stage2RainPrepared = true;
        preparedRainSeed = rain.seed;
    }

    private Material GetRainMaterial(Material source)
    {
        if (source == null || (!source.HasProperty(RainBrightnessId) && !source.HasProperty(FireAgeScaleId))) return source;
        if (!rainSmokeMaterials.TryGetValue(source,out Material shared))
        {
            shared = new Material(source) { hideFlags = HideFlags.HideAndDontSave };
            if (source.HasProperty(FireAgeScaleId)) shared.renderQueue = Mathf.Max(source.renderQueue,3014);
            rainSmokeMaterials.Add(source,shared);
        }
        return shared;
    }

    private void ConfigureStage2RainSlot(SwarmSlot slot,int layer)
    {
        if (slot.bowShock != null)
        {
            slot.bowShock.enableLod = true;
            slot.bowShock.forceLodPreview = layer;
            // 每个固定 LOD 共享一份材质，远到近连续绘制，保留烟尾和爆炸的队列顺序。
            var shockRenderer = slot.bowShock.GetComponent<MeshRenderer>();
            Material source = shockRenderer.sharedMaterial;
            if (source != null)
            {
                if (rainShockMaterials[layer] == null)
                    rainShockMaterials[layer] = new Material(source) { hideFlags = HideFlags.HideAndDontSave, enableInstancing = true, renderQueue = source.renderQueue + 2 - layer };
                shockRenderer.sharedMaterial = rainShockMaterials[layer];
            }
            slot.bowShock.shellLength = RainShellLength;
            slot.bowShock.tailFlare = 0.16f;
        }
        if (layer == 0 && slot.fragments != null)
        {
            slot.fragments.followRainParent = true;
            slot.fragments.poolFireballs = true;
            slot.fragments.fireballMaterial = GetRainMaterial(slot.fragments.fireballMaterial);
            slot.fragments.trailMaterial = GetRainMaterial(slot.fragments.trailMaterial);
            slot.fragments.debrisMaterial = GetRainMaterial(slot.fragments.debrisMaterial);
        }
        foreach (ParticleSystem ps in slot.particles)
        {
            if (ps == null) continue;
            var main = ps.main;
            main.prewarm = false;
            if (layer == 0)
            {
                main.scalingMode = ParticleSystemScalingMode.Hierarchy;
                main.customSimulationSpace = slot.root.parent;
                // 第二镜同源烟粒子共用一份材质，第一镜继续使用原材质。
                var smokeRenderer = ps.GetComponent<ParticleSystemRenderer>();
                if (smokeRenderer != null) smokeRenderer.sharedMaterial = GetRainMaterial(smokeRenderer.sharedMaterial);
                main.simulationSpace = ParticleSystemSimulationSpace.Custom;
            }
            else main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = Mathf.Min(main.maxParticles,layer == 0 ? 24 : layer == 1 ? 14 : 8);
        }
    }

    //--------------------第二镜共享烟尾--------------------
    //--------------------第二镜次生火球--------------------
    private readonly ParticleSystem[] rainBalls = new ParticleSystem[3];
    private readonly ParticleSystem.Particle[][] ballBuffers = new ParticleSystem.Particle[3][];
    private readonly int[] ballCounts = new int[3];
    private readonly ParticleSystem.Particle[] ballScratch = new ParticleSystem.Particle[40];

    private void CollectRainFireballs()
    {
        Array.Clear(ballCounts,0,ballCounts.Length);
        for (int i = rainPoolFirstSlot; i < rainPoolFirstSlot + rainPoolNear; i++)
        {
            var fragments = swarmSlots[i].fragments;
            if (fragments == null || !fragments.isActiveAndEnabled) continue;
            var source = fragments.RainFireballs;
            int lod = fragments.CurrentLodLevel;
            if (source == null || (uint)lod >= rainBalls.Length) continue;
            int count = source.GetParticles(ballScratch);
            if (count == 0) continue;
            if (rainBalls[lod] == null)
            {
                var ps = rainBalls[lod] = Instantiate(source,swarmPoolRoot.transform,false);
                ps.name = "RainFireballPool_LOD" + lod;
                SetHideFlagsRecursive(ps.gameObject,HideFlags.HideAndDontSave);
                ps.Stop(false,ParticleSystemStopBehavior.StopEmittingAndClear);
                ps.transform.SetLocalPositionAndRotation(Vector3.zero,Quaternion.identity);
                ps.transform.localScale = Vector3.one;
                var main = ps.main;
                main.playOnAwake = false;
                main.simulationSpace = ParticleSystemSimulationSpace.World;
                main.scalingMode = ParticleSystemScalingMode.Local;
                main.maxParticles = rainPoolNear * ballScratch.Length;
                ballBuffers[lod] = new ParticleSystem.Particle[main.maxParticles];
                var emission = ps.emission;
                emission.enabled = false;
                var trails = ps.trails;
                trails.enabled = false;
                var noise = ps.noise;
                noise.enabled = false;
                var renderer = ps.GetComponent<ParticleSystemRenderer>();
                renderer.renderMode = ParticleSystemRenderMode.Stretch;
                renderer.sharedMaterials = new[] { fragments.fireballMaterial };
                renderer.sortMode = ParticleSystemSortMode.Distance;
                editMpb ??= new MaterialPropertyBlock();
                editMpb.Clear();
                editMpb.SetFloat("_LodTier",lod);
                renderer.SetPropertyBlock(editMpb);
            }
            var settings = source.main;
            var space = settings.simulationSpace;
            Transform basis = space == ParticleSystemSimulationSpace.Local ? source.transform : space == ParticleSystemSimulationSpace.Custom ? settings.customSimulationSpace : null;
            Matrix4x4 matrix = basis != null ? basis.localToWorldMatrix : Matrix4x4.identity;
            float scale = Mathf.Abs(settings.scalingMode == ParticleSystemScalingMode.Hierarchy ? source.transform.lossyScale.x : source.transform.localScale.x);
            for (int j = 0; j < count; j++)
            {
                var particle = ballScratch[j];
                particle.position = matrix.MultiplyPoint3x4(particle.position);
                particle.velocity = matrix.MultiplyVector(particle.velocity);
                particle.startSize *= scale;
                ballBuffers[lod][ballCounts[lod]++] = particle;
            }
        }
        for (int lod = 0; lod < rainBalls.Length; lod++)
        {
            var ps = rainBalls[lod];
            if (ps == null) continue;
            if (ballCounts[lod] > 0) ps.SetParticles(ballBuffers[lod],ballCounts[lod]);
            else if (ps.particleCount > 0) ps.Clear(false);
        }
    }

    private sealed class RainTrailPool
    {
        public ParticleSystem ps;
        public ParticleSystem.Particle[] particles = Array.Empty<ParticleSystem.Particle>();
        public readonly List<Vector4> data = new List<Vector4>();
        public Vector4[] trailData = Array.Empty<Vector4>();
        public int capacity, writeCount;
        public bool useCustom, customDirty;

        public void Reserve(int trails)
        {
            if (capacity > particles.Length) particles = new ParticleSystem.Particle[capacity];
            if (useCustom && trailData.Length <= trails) trailData = new Vector4[trails + 1];
            if (useCustom && capacity > data.Capacity) data.Capacity = capacity;
            var main = ps.main;
            if (main.maxParticles != capacity) main.maxParticles = capacity;
        }

        public void SubmitRebuild()
        {
            if (ps == null) return;
            if (writeCount == 0) ps.Clear(false);
            else ps.SetParticles(particles,writeCount);
            customDirty = useCustom && writeCount > 0;
        }

        public void SyncCustom()
        {
            if (!customDirty || ps == null) return;
            customDirty = false;
            int count = ps.particleCount;
            if (count == 0) return;
            if (particles.Length < count) particles = new ParticleSystem.Particle[count];
            int live = ps.GetParticles(particles);
            data.Clear();
            for (int i = 0; i < live; i++)
            {
                uint id = particles[i].randomSeed >> 16; // Unity may reorder surviving particles.
                data.Add(id < (uint)trailData.Length ? trailData[id] : Vector4.zero);
            }
            if (live > 0) ps.SetCustomParticleData(data,ParticleSystemCustomData.Custom1);
        }
    }

    private readonly RainTrailPool[] rainTrails = { new RainTrailPool(),new RainTrailPool(),new RainTrailPool() };
    private float rainTrailTime = -1f;
    private ParticleSystem trailSource;

    private void PrepareRainTrailPool(RainTrailPool pool,Transform space,bool mid,float fireScale)
    {
        if (pool.capacity == 0)
        {
            if (pool.ps != null) pool.ps.Clear(false);
            return;
        }
        bool impact = pool.useCustom = pool == rainTrails[2];
        if (pool.ps == null)
        {
            var ps = pool.ps = Instantiate(trailSource,swarmPoolRoot.transform,false);
            ps.name = impact ? "RainImpactSmokePool" : mid ? "RainMidSmokePool" : "RainNearSmokePool";
            SetHideFlagsRecursive(ps.gameObject,HideFlags.HideAndDontSave);
            ps.transform.SetLocalPositionAndRotation(Vector3.zero,Quaternion.identity);
            ps.transform.localScale = Vector3.one;
            ps.gameObject.SetActive(true);
            ps.Stop(true,ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.playOnAwake = false;
            main.prewarm = false;
            main.stopAction = ParticleSystemStopAction.None;
            main.simulationSpeed = 1f;
            if (!impact) main.customSimulationSpace = space;
            main.simulationSpace = impact ? ParticleSystemSimulationSpace.World : ParticleSystemSimulationSpace.Custom;
            main.scalingMode = ParticleSystemScalingMode.Local;
            main.startRotation3D = false;
            var emission = ps.emission;
            emission.enabled = false;
            var custom = ps.customData;
            custom.enabled = false;
            if (impact)
            {
                var size = ps.sizeOverLifetime;
                size.size = ImpactSmokeSizeCurve;
                size.enabled = true;
                var color = ps.colorOverLifetime;
                color.color = ImpactSmokeColorGradient;
                color.enabled = true;
            }
            var renderer = ps.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.alignment = ParticleSystemRenderSpace.View;
            renderer.sortMode = ParticleSystemSortMode.Distance;
            renderer.sharedMaterial = GetRainMaterial(renderer.sharedMaterial);
            var streams = new List<ParticleSystemVertexStream>
            {
                ParticleSystemVertexStream.Position,ParticleSystemVertexStream.Tangent,ParticleSystemVertexStream.Normal,ParticleSystemVertexStream.Color,
                ParticleSystemVertexStream.UV,ParticleSystemVertexStream.AgePercent,ParticleSystemVertexStream.Center,ParticleSystemVertexStream.SizeXY
            };
            if (impact) streams.Add(ParticleSystemVertexStream.Custom1XY);
            renderer.SetActiveVertexStreams(streams);
        }
        pool.Reserve(rainPoolCount);
        var r = pool.ps.GetComponent<ParticleSystemRenderer>();
        editMpb ??= new MaterialPropertyBlock();
        r.GetPropertyBlock(editMpb);
        editMpb.SetFloat("_PooledTrail",impact ? 1f : 0f);
        editMpb.SetFloat("_MidTrail",mid ? 1f : 0f);
        editMpb.SetFloat("_ImpactTrailFade",1f);
        editMpb.SetVector("_RainTint",mid ? new Vector4(0.65f,0.49f,0.31f,0.72f) : Vector4.one);
        editMpb.SetFloat(FireAgeScaleId,fireScale);
        editMpb.SetFloat(RainBrightnessId,Mathf.Max(0f,Stage2Rain.masterBrightness));
        r.SetPropertyBlock(editMpb);
    }

    private void AppendRainTrail(SwarmSlot slot,float elapsed,float progress,float fade,bool rebuild)
    {
        if (!slot.drawTrail) return;
        bool mid = slot.trailMid > 0f;
        var pool = rainTrails[slot.isImpact ? 2 : mid ? 1 : 0];
        if (pool.ps == null) return;
        if (pool.useCustom)
        {
            uint id = slot.trailSamples[0].seed >> 16;
            Vector4 custom = new Vector4(fade,slot.trailMid,0f,0f);
            if (id < (uint)pool.trailData.Length && !pool.trailData[id].Equals(custom))
            {
                pool.trailData[id] = custom;
                pool.customDirty = true;
            }
        }
        if (fade <= 0f || elapsed < 0f || slot.nextTrailSample > slot.trailIntervals) return;
        Vector3 start = slot.rainFrom, path = slot.rainTo - start;
        float scale = Mathf.Abs(slot.root.lossyScale.x) * slot.trailWidth;
        float motionScale = scale;
        if (!slot.isImpact)
        {
            Transform parent = slot.root.parent, space = mid ? rainMid : rainForeground;
            if (parent != space)
            {
                start = space.InverseTransformPoint(parent.TransformPoint(start));
                path = space.InverseTransformVector(parent.TransformVector(path));
            }
            motionScale /= Mathf.Max(0.0001f,Mathf.Abs(space.lossyScale.x)); // World size to simulation units.
        }
        for (int i = slot.nextTrailSample; i <= slot.trailIntervals; i++)
        {
            ref var sample = ref slot.trailSamples[i];
            if (sample.offset > progress) break;
            slot.nextTrailSample = i + 1;
            float age = Mathf.Max(0f,elapsed - sample.birthTime);
            float remaining = sample.life - age;
            if (!(remaining > 0.0001f)) continue;
            float width = sample.size * motionScale;
            Vector3 velocity = (sample.drift + Vector3.up * 0.14f) * (width / sample.life);
            var particle = new ParticleSystem.Particle
            {
                position = start + path * sample.offset + sample.drift * (0.8f * width) + velocity * age,
                velocity = velocity, startSize = sample.size * scale, startColor = sample.color,
                rotation = sample.angle + sample.spin * age, angularVelocity = sample.spin,
                startLifetime = sample.life, remainingLifetime = remaining, randomSeed = sample.seed
            };
            if (rebuild)
            {
                if (pool.writeCount >= pool.particles.Length) break;
                pool.particles[pool.writeCount++] = particle;
            }
            else
            {
                pool.ps.Emit(new ParticleSystem.EmitParams { particle = particle, applyShapeToPosition = false },1);
                if (pool.useCustom) pool.customDirty = true;
            }
        }
    }

    //--------------------第二镜陨石雨砸地--------------------
    private Transform ResolveStage2ImpactGround()
    {
        var groundOverride = Stage2Rain.impactGround;
        if (groundOverride != null) return groundOverride;
        if (meteorSwarm != null && meteorSwarm.rainGround != null) return meteorSwarm.rainGround;
        var scene = gameObject.scene;
        if (scene.IsValid() && scene.isLoaded)
            foreach (var root in scene.GetRootGameObjects())
                if (root.name == "Plane") return root.transform;
        return null;
    }

    private void PositionRainForeground(Vector3 cameraPos)
    {
        if (rainForeground != null)
        {
            rainForeground.position = cameraPos * (1f - rainForeground.localScale.x);
            if (rainClose != null) rainClose.position = Vector3.Lerp(cameraPos,rainForeground.position,rainClose.localScale.x);
        }
    }

    private void PrepareGroundWaves(Transform ground, Vector3 forward, List<SwarmSlot> slots, int firstSlot, Material burst)
    {
        var track = Stage2Rain;
        var rain = track.settings;
        if (!fracturedGround.Prepare(ground, rainCameraEnd, forward, burst, track.impact.burstStyle, track.impactBurstDomeFire, track.impactBurstNoise)) return;
        for (int j = 0; j < rain.near.count + rain.mid.count; j++)
        {
            var source = slots[firstSlot + j];
            if (!source.isImpact) continue;
            bool mid = j >= rain.near.count;
            fracturedGround.AddWave(source.rainTo, source.rainEndTime, mid ? 0.78f : 1f);
            fracturedGround.AddRidge(source.rainTo, source.ridgeSize, source.rainEndTime, source.burstSeed, mid, source.closeFaceParams);
        }
    }

    private Vector3 RainCameraPosition(float timeSec)
    {
        float u = Mathf.Clamp01((timeSec - cameraCutPullback.startTime) / Mathf.Max(cameraCutPullback.endTime - cameraCutPullback.startTime,0.0001f));
        return EvaluateQuadraticBezier(rainCameraStart,rainCameraControl,rainCameraEnd,cameraCutPullback.MotionAt(u));
    }

    private static void SetRainParticleSpace(SwarmSlot slot,bool world)
    {
        if (slot.fragments != null) slot.fragments.followRainParent = !world;
        foreach (var ps in slot.particles)
        {
            if (!ps) continue;
            var main = ps.main;
            main.scalingMode = ParticleSystemScalingMode.Hierarchy; // 根节点已乘距离倍率，粒径随层级缩放一次
            if (!world) main.customSimulationSpace = slot.root.parent;
            main.simulationSpace = world ? ParticleSystemSimulationSpace.World : ParticleSystemSimulationSpace.Custom;
        }
    }

    private void EvaluateStage2Rain(float timeSec,float start,float end,float impactStart,float impactEnd,bool rainActive,bool impactActive,int firstSlot,int count,ref SwarmLodStats stats)
    {
        var track = Stage2Rain;
        bool refreshRain = !stage2RainPrepared || preparedRainSeed != track.settings.seed || preparedRainStart != start || preparedRainEnd != end || preparedImpactStart != impactStart || preparedImpactEnd != impactEnd || (impactPlane != null && preparedGroundY != impactPlane.position.y);
        if (refreshRain)
        {
            if (!TryGetRainBasis(out var basis, out var startBasis)) return;
            PrepareStage2Rain(basis,startBasis,firstSlot,start,end,impactStart,impactEnd);
            preparedImpactStart = impactStart;
            preparedImpactEnd = impactEnd;
            preparedRainStart = start;
            preparedRainEnd = end;
        }

        // 以相机为中心等比压缩近景，保持投影大小和飞行轨迹，避开大陨石深度。
        Vector3 cameraPos = RainCameraPosition(timeSec);
        if (rainMid != null) rainMid.position = cameraPos * (1f - rainMid.localScale.x);
        PositionRainForeground(cameraPos);
        bool playing = Application.isPlaying;
        var impact = track.impact;
        fracturedGround.Evaluate(timeSec,impactActive && impact.burstEnabled && impact.burstStyle.groundCrackWidth > 0);
        bool useFire = impactActive && burstFire != null && burstFire.gameObject.activeSelf && impact.burstEnabled && impact.burstFireEnabled;
        if (!useFire && burstFire != null && burstFireTime >= 0f) burstFire.Clear(false);
        float delta = timeSec - burstFireTime;
        bool rebuildFire = !playing || burstFireTime < 0f || delta < 0f || delta > 0.1f;
        float trailDelta = timeSec - rainTrailTime;
        bool rebuildTrails = !playing || refreshRain || rainTrailTime < 0f || trailDelta < 0f || trailDelta > 0.1f;
        bool advanceTrails = rebuildTrails || trailDelta > 0f;
        if (rebuildTrails)
        {
            foreach (var pool in rainTrails)
            {
                pool.writeCount = 0;
                pool.data.Clear();
                pool.customDirty = false;
            }
            for (int i = firstSlot; i < firstSlot + count; i++) swarmSlots[i].nextTrailSample = 0;
        }
        else if (advanceTrails)
        {
            foreach (var pool in rainTrails)
            {
                if (pool.ps == null || pool.ps.particleCount == 0) continue;
                if (pool.useCustom ? impactActive : rainActive) pool.ps.Simulate(trailDelta,false,false,false);
                else pool.ps.Clear(false);
            }
        }
        int written = 0;
        // Advance only by timeline time. Rebuild on seeks rather than replaying missed bursts.
        if (useFire && rebuildFire && playing) burstFire.Clear(false);
        if (useFire && !rebuildFire && delta > 0f && burstFire.particleCount > 0)
            burstFire.Simulate(delta,false,false,false);
        for (int i = firstSlot; i < firstSlot + count; i++)
        {
            SwarmSlot slot = swarmSlots[i];
            if (!(slot.isImpact ? impactActive : rainActive))
            {
                if (slot.root.gameObject.activeSelf) slot.root.gameObject.SetActive(false);
                if (slot.burst != null && slot.burst.enabled) slot.burst.enabled = false;
                if (slot.burstRidges != null && slot.burstRidges.enabled) slot.burstRidges.enabled = false;
                slot.burstFireEmitted = slot.wasVisibleInPlay = false;
                slot.lastAgeInPlay = -1f;
                continue;
            }
            float age = timeSec - slot.rainStartTime;
            if (slot.isImpact && slot.burst != null)
            {
                EvaluateImpactBurst(slot,timeSec - slot.rainEndTime,impact,i - firstSlot >= rainPoolNear);
                if (useFire && (playing || track.impactSimulate))
                {
                    float elapsed = timeSec - slot.rainEndTime - impact.burstDuration * BurstFireDelay;
                    if (elapsed >= 0f && elapsed < 0.72f && (rebuildFire || !slot.burstFireEmitted))
                        EmitBurstFire(slot,i - firstSlot,elapsed,impact,rebuildFire,ref written);
                    slot.burstFireEmitted = elapsed >= 0f;
                }
            }
            if (slot.isImpact && (age < 0f || timeSec > slot.impactHoldEndTime))
            {
                if (slot.root.gameObject.activeSelf)
                {
                    if (advanceTrails && age >= 0f && !rebuildTrails) AppendRainTrail(slot,age,1f,0f,false);
                    float fade = age < 0f ? 1f : 0f;
                    if (slot.bowShock != null) slot.bowShock.SetImpactFade(fade);
                    slot.root.gameObject.SetActive(false);
                }
                slot.wasVisibleInPlay = false;
                continue;
            }
            float u = Mathf.Clamp01(age / Mathf.Max(slot.rainEndTime - slot.rainStartTime,0.0001f));
            float progress = slot.isImpact ? u : u * Mathf.Lerp(slot.rainInitialSpeed,1f,u);
            Vector3 pos = Vector3.LerpUnclamped(slot.rainFrom,slot.rainTo,progress);
            bool hit = slot.isImpact && (pos.y <= slot.impactGroundY + 0.001f || timeSec >= slot.rainEndTime);
            slot.root.localPosition = hit ? slot.rainTo : pos; // 砸地组父级为世界单位变换
            bool activated = !slot.root.gameObject.activeSelf;
            if (activated) slot.root.gameObject.SetActive(true);
            if (refreshRain && !activated && slot.bowShock != null) slot.bowShock.RefreshLodNow();
            if (slot.isImpact)
            {
                bool resetImpact = activated || !slot.wasVisibleInPlay || age < slot.lastAgeInPlay || (slot.impactHidden && !hit);
                if (!slot.particlesRefreshedAfterEnable)
                {
                    slot.particles = slot.root.GetComponentsInChildren<ParticleSystem>(true);
                    slot.particlesRefreshedAfterEnable = true;
                    SetRainParticleSpace(slot,true);
                }
                if (resetImpact || hit != slot.impactHidden) SetImpactHidden(slot,hit);
                float afterHit = Mathf.Max(0f,timeSec - slot.rainEndTime);
                float hold = Mathf.Max(0.0001f,slot.impactHoldEndTime - slot.rainEndTime); // 末颗陨石可能只剩片段末尾的一小段时间
                float fadeT = hit ? Mathf.Clamp01(afterHit / hold) : 0f;
                float bowFade = 1f - Mathf.SmoothStep(0f,1f,fadeT / 0.55f);
                float smokeFade = 1f - Mathf.SmoothStep(0f,1f,(fadeT - 0.05f) / 0.95f);
                if (slot.bowShock != null) slot.bowShock.SetImpactFade(bowFade);
                if (advanceTrails && (playing || track.impactSimulate)) AppendRainTrail(slot,age,u,smokeFade,rebuildTrails);
                if ((playing && resetImpact) || (!playing && track.impactSimulate && (resetImpact || age != slot.lastAgeInPlay)))
                {
                    foreach (var ps in slot.particles)
                    {
                        if (!ps || !ps.gameObject.activeInHierarchy) continue;
                        if (resetImpact) ps.Clear(false);
                        if (!playing || hit || age > Time.deltaTime)
                        {
                            var emission = ps.emission;
                            emission.enabled = true;
                            float flightTime = Mathf.Max(0f,slot.rainEndTime - slot.rainStartTime);
                            ps.Simulate(hit ? flightTime : age,false,true,false);
                            if (hit)
                            {
                                emission.enabled = false;
                                if (afterHit > 0f) ps.Simulate(afterHit,false,false,false);
                            }
                        }
                        if (playing) ps.Play(false);
                    }
                }
                slot.wasVisibleInPlay = true;
                slot.lastAgeInPlay = age;
                AccumulateLodStat(ref stats,slot.bowShock);
                continue;
            }
            if (advanceTrails && (playing || track.simulateParticlesInEditMode)) AppendRainTrail(slot,age,progress,1f,rebuildTrails);
            if (slot.particles.Length == 0)
            {
                AccumulateLodStat(ref stats,slot.bowShock);
                continue;
            }
            if (!slot.particlesRefreshedAfterEnable)
            {
                slot.particles = slot.root.GetComponentsInChildren<ParticleSystem>(includeInactive:false);
                slot.particlesRefreshedAfterEnable = true;
            }
            bool restart = activated || !slot.wasVisibleInPlay || age + 0.05f < slot.lastAgeInPlay;
            bool preview = !playing && track.simulateParticlesInEditMode && (restart || Mathf.Abs(age - slot.lastAgeInPlay) >= 0.05f);
            if ((playing && restart) || preview)
            {
                foreach (ParticleSystem ps in slot.particles)
                {
                    if (ps == null || !ps.gameObject.activeInHierarchy) continue;
                    ps.Simulate(Mathf.Min(age,0.45f),withChildren:false,restart:true,fixedTimeStep:false);
                    if (playing) ps.Play(false);
                }
                slot.lastAgeInPlay = age;
            }
            else if (playing) slot.lastAgeInPlay = age;
            slot.wasVisibleInPlay = true;
            AccumulateLodStat(ref stats,slot.bowShock);
        }
        if (rebuildTrails) foreach (var pool in rainTrails) pool.SubmitRebuild();
        if (advanceTrails) rainTrails[2].SyncCustom();
        rainTrailTime = timeSec;
        if (!playing) CollectRainFireballs();
        if (useFire && rebuildFire) burstFire.SetParticles(burstFireBuffer,written);
        burstFireTime = useFire ? timeSec : -1f;
    }

    private void EvaluateMeteorSwarm(float timeSec)
    {
        SwarmLodStats stats = default;
        if (appliedMeteorRoot != null && appliedMeteorRoot.gameObject.activeInHierarchy)
        {
            AccumulateLodStat(ref stats, cachedMainBowShock);
        }

        int count = GetSwarmCount(), rainCount = GetStage2RainCount(out bool rainActive,out bool impactActive);
        GetStage2RainRange(out float rainStart,out float rainEnd);
        GetStage2ImpactRange(out float impactStart,out float impactEnd);
        rainActive &= timeSec >= rainStart && timeSec <= rainEnd;
        impactActive &= timeSec >= impactStart && timeSec <= impactEnd;
        if (rainCount > 0 && (rainActive || impactActive))
        {
            EnsureLayeredSwarmPool(count,rainCount);
            if (rainPoolCount > 0) EvaluateStage2Rain(timeSec,rainStart,rainEnd,impactStart,impactEnd,rainActive,impactActive,rainPoolFirstSlot,rainPoolCount,ref stats);
            else HideAllSwarmSlots();
            lastSwarmLodStats = stats;
            return;
        }
        if (count == 0)
        {
            if (rainCount == 0) RestoreMeteorSwarm();
            else HideAllSwarmSlots();
            lastSwarmLodStats = stats;
            return;
        }

        float start = meteorSwarm.startTime;
        float end = Mathf.Max(meteorSwarm.endTime, start + 0.05f);
        if (timeSec < start || timeSec > end)
        {
            HideAllSwarmSlots();
            lastSwarmLodStats = stats;
            return;
        }

        if (stage2RainPrepared) HideAllSwarmSlots();
        EnsureLayeredSwarmPool(count,rainCount);
        if (rainPoolFirstSlot == 0)
        {
            lastSwarmLodStats = stats;
            return;
        }

        FixedCameraBasis basis = ResolveFixedYHSmokeCameraBasis(true);
        float span = end - start;
        float notchRad = Mathf.Clamp(meteorSwarm.topNotchDegrees, 0f, 85f) * Mathf.Deg2Rad;
        float usableArc = Mathf.Max(0.1f, Mathf.PI * 2f - notchRad * 2f);
        float sectorStep = usableArc / count;

        float rMin = Mathf.Max(0.05f, Mathf.Min(meteorSwarm.startRingRadius.x, meteorSwarm.startRingRadius.y));
        float rMax = Mathf.Max(rMin + 0.01f, Mathf.Max(meteorSwarm.startRingRadius.x, meteorSwarm.startRingRadius.y));
        float sMin = Mathf.Max(0.05f, Mathf.Min(meteorSwarm.scaleRange.x, meteorSwarm.scaleRange.y));
        float sMax = Mathf.Max(sMin, Mathf.Max(meteorSwarm.scaleRange.x, meteorSwarm.scaleRange.y));
        float dStartMin = Mathf.Max(10f, Mathf.Min(meteorSwarm.spawnDistanceRange.x, meteorSwarm.spawnDistanceRange.y));
        float dStartMax = Mathf.Max(dStartMin, Mathf.Max(meteorSwarm.spawnDistanceRange.x, meteorSwarm.spawnDistanceRange.y));
        float dEndMin = Mathf.Max(8f, Mathf.Min(meteorSwarm.endDistanceRange.x, meteorSwarm.endDistanceRange.y));
        float dEndMax = Mathf.Max(dEndMin, Mathf.Max(meteorSwarm.endDistanceRange.x, meteorSwarm.endDistanceRange.y));
        float overallScale = Mathf.Max(0.05f, meteorSwarm.overallScale);
        float staggerMax = Mathf.Clamp(meteorSwarm.staggerSpread, 0f, 0.75f);
        float spread = Mathf.Max(0.5f, meteorSwarm.outwardSpread);
        int seed = meteorSwarm.randomSeed;
        AnimationCurve diveCurve = meteorSwarm.diveProgressCurve;
        bool hasDiveCurve = diveCurve != null && diveCurve.length > 0;

        for (int i = 0; i < count; i++)
        {
            SwarmSlot slot = swarmSlots[i];
            if (slot == null || slot.root == null) continue;

            float delayNorm = SwarmHash01(seed, i, 0) * staggerMax;
            float localStart = start + delayNorm * span;
            if (timeSec < localStart)
            {
                if (slot.root.gameObject.activeSelf)
                {
                    slot.root.gameObject.SetActive(false);
                }
                slot.wasVisibleInPlay = false;
                slot.lastAgeInPlay = -1f;
                continue;
            }

            float localSpan = Mathf.Max(end - localStart, 0.05f);
            float localU = Mathf.Clamp01((timeSec - localStart) / localSpan);
            float localAgeSec = Mathf.Max(0f, timeSec - localStart);
            float diveT = hasDiveCurve ? Mathf.Clamp01(diveCurve.Evaluate(localU)) : localU;

            // 分层环形均匀分布 + 确定性抖动（0 弧度=正上方 12 点，自动避开顶部主角 YHSmoke）
            float jitter = (SwarmHash01(seed, i, 1) - 0.5f) * 0.70f * sectorStep;
            float theta = notchRad + (i + 0.5f) * sectorStep + jitter;
            float ringR = Mathf.Lerp(rMin, rMax, SwarmHash01(seed, i, 2));

            // 以屏幕中心 (0.5, 0.5) 环绕排布；水平略展宽贴合 16:9 / 21:9 宽银幕云壁构图
            Vector2 dir2D = new Vector2(Mathf.Sin(theta), Mathf.Cos(theta));
            Vector2 startVp = new Vector2(0.5f + dir2D.x * ringR * 1.12f, 0.5f + dir2D.y * ringR);
            Vector2 endVp = new Vector2(
                0.5f + dir2D.x * ringR * 1.12f * spread,
                0.5f + dir2D.y * ringR * spread + meteorSwarm.verticalDrop
            );

            float spawnDist = Mathf.Lerp(dStartMin, dStartMax, SwarmHash01(seed, i, 3));
            float endDist = Mathf.Lerp(dEndMin, dEndMax, SwarmHash01(seed, i, 4));
            if (endDist > spawnDist - 5f) endDist = Mathf.Max(8f, spawnDist - 10f);

            Vector3 startPos = basis.ProjectViewportPoint(spawnDist, startVp, true, Vector2.zero);
            Vector3 endPos = basis.ProjectViewportPoint(endDist, endVp, true, Vector2.zero);

            // 严格世界空间 3D 直线推进（绝不拐弯）
            Vector3 targetPos = Vector3.Lerp(startPos, endPos, diveT);
            float randScale = Mathf.Lerp(sMin, sMax, SwarmHash01(seed, i, 5));

            slot.root.position = targetPos;
            slot.root.localScale = slot.baseScale * (overallScale * randScale);

            if (meteorSwarm.alignMeteorForward)
            {
                Vector3 tailDir = startPos - endPos;
                if (tailDir.sqrMagnitude < 0.0001f) tailDir = targetPos - basis.origin;
                if (tailDir.sqrMagnitude < 0.0001f) tailDir = basis.forward;
                tailDir.Normalize();
                Vector3 upRef = Vector3.Cross(tailDir, basis.right).sqrMagnitude > 0.001f ? basis.up : Vector3.forward;
                slot.root.rotation = Quaternion.LookRotation(tailDir, upRef);
            }

            if (slot.rockVisual != null && meteorSwarm.rockSpinSpeed.sqrMagnitude > 0.0001f)
            {
                float spinDir = (i % 2 == 0) ? 1f : -1f;
                slot.rockVisual.localRotation = slot.savedRockLocalRot * Quaternion.Euler(meteorSwarm.rockSpinSpeed * (localAgeSec * spinDir));
            }

            if (Application.isPlaying)
            {
                bool restarted = !slot.wasVisibleInPlay || localAgeSec + 0.05f < slot.lastAgeInPlay;
                if (!slot.root.gameObject.activeSelf)
                {
                    slot.root.gameObject.SetActive(true);
                }
                if (!slot.particlesRefreshedAfterEnable)
                {
                    slot.particles = slot.root.GetComponentsInChildren<ParticleSystem>(includeInactive: true);
                    slot.particlesRefreshedAfterEnable = true;
                }
                if (slot.bowShock != null) slot.bowShock.RefreshLodNow();
                if (slot.fragments != null) slot.fragments.RefreshLodNow();
                if (restarted && slot.particles != null)
                {
                    for (int p = 0; p < slot.particles.Length; p++)
                    {
                        ParticleSystem ps = slot.particles[p];
                        if (ps == null) continue;
                        ps.Stop(false, ParticleSystemStopBehavior.StopEmittingAndClear);
                        ps.Play(false);
                    }
                }
                slot.wasVisibleInPlay = true;
                slot.lastAgeInPlay = localAgeSec;
            }
            else
            {
                if (!slot.root.gameObject.activeSelf)
                {
                    slot.root.gameObject.SetActive(true);
                }
                if (!slot.particlesRefreshedAfterEnable)
                {
                    slot.particles = slot.root.GetComponentsInChildren<ParticleSystem>(includeInactive: true);
                    slot.particlesRefreshedAfterEnable = true;
                }
                if (slot.bowShock != null) slot.bowShock.RefreshLodNow();
                if (slot.fragments != null) slot.fragments.RefreshLodNow();
                if (meteorSwarm.simulateParticlesInEditMode && slot.particles != null)
                {
                    for (int p = 0; p < slot.particles.Length; p++)
                    {
                        ParticleSystem ps = slot.particles[p];
                        if (ps == null) continue;
                        ps.Simulate(localAgeSec, withChildren: false, restart: true, fixedTimeStep: false);
                    }
                }
            }

            AccumulateLodStat(ref stats, slot.bowShock);
        }

        lastSwarmLodStats = stats;
    }
}
