using System;
using System.Collections.Generic;
using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

/// <summary>
/// 星铁爆发特效连贯动作总控脚本：
/// - 编辑模式：使用临时 MaterialPropertyBlock 实时预览/拖进度条/慢放，零污染 .mat 资产；
/// - 运行模式：为每层克隆独立运行时 Material 并在 OnDestroy 自动销毁，100% 保持 URP SRP Batcher 合批；
/// - 支持无缝对接 Unity Timeline / Animation（只需对 currentTime K 帧即可）。
/// </summary>
[ExecuteAlways]
[DisallowMultipleComponent]
public sealed class BurstSequenceController : MonoBehaviour
{
    public enum LayerKind
    {
        ChargeFlash,
        OuterPurpleMist,
        HollowStarImplosion,
        BurstShockwaveRing,
        BurstLightBeams,
        BurstImplosionParticles,
        BurstRedSquareParticles,
        BurstEnergyCrackles
    }

    [Serializable]
    public sealed class LayerTrack
    {
        public string label;
        public LayerKind kind;
        public Renderer targetRenderer;
        public bool enabled = true;
        public float startTime = 0f;
        public float endTime = 1f;
        public AnimationCurve valueCurve = AnimationCurve.Linear(0f, 0f, 1f, 1f);
        public bool hideOutsideWindow = true;

        [Tooltip("仅对支持 _EndFadeOut 的层生效（如 HollowStarImplosion / BurstLightBeams），<=0 使用材质原值")]
        [Range(0f, 0.5f)]
        public float overrideEndFadeOut = 0f;
    }

    [Header("Playback Controls")]
    [Min(0.2f)]
    public float totalDuration = 2.4f;

    [Tooltip("当前播放时间（秒）。Timeline / Animation 直接 K 此属性即可驱动整套连贯动作")]
    public float currentTime = 0f;

    [Range(0.05f, 3.0f)]
    public float playbackSpeed = 1.0f;

    public bool playOnEnable = true;
    public bool loop = true;

    [Tooltip("编辑模式下勾选后可在 Inspector 里直接播放或拖动 Current Time 实时预览")]
    public bool previewInEditMode = true;

    [Header("Choreographed Tracks")]
    public List<LayerTrack> tracks = new List<LayerTrack>();

    // Shader Property IDs（零字符串 GC；各 Shader 已移除多余自播/循环开关，单轨每帧仅写入 1 个浮点进度）
    private static readonly int IdProgress = Shader.PropertyToID("_Progress");
    private static readonly int IdBurstProgress = Shader.PropertyToID("_BurstProgress");
    private static readonly int IdCharge = Shader.PropertyToID("_Charge");
    private static readonly int IdEndFadeOut = Shader.PropertyToID("_EndFadeOut");

    // 运行时克隆材质缓存（100% SRP Batcher 友好，不打断合批；并行数组实现 O(1) 零哈希读取）
    private readonly Dictionary<Renderer, Material> runtimeMaterials = new Dictionary<Renderer, Material>();
    private readonly Dictionary<Renderer, Material> originalSharedMaterials = new Dictionary<Renderer, Material>();
    private Renderer[] cachedRenderers;
    private Material[] trackRuntimeMats;
    private float[] cachedEndFadeOut;

    // 编辑模式临时 MPB（不改脏 .mat 文件）
    private MaterialPropertyBlock editMpb;

    private bool isPlayingRuntime;
    private float lastEvaluatedTime = float.NaN;
#if UNITY_EDITOR
    private bool isPlayingInEditor;
    private double lastEditorTime;
#endif

    private void Reset()
    {
        BuildDefaultTracks();
        AutoBindChildren();
    }

    private void OnEnable()
    {
        if (tracks == null || tracks.Count == 0)
        {
            BuildDefaultTracks();
            AutoBindChildren();
        }

        if (Application.isPlaying)
        {
            ClearEditModeBlocks();
            PrepareRuntimeMaterials();
            isPlayingRuntime = playOnEnable;
            if (playOnEnable) currentTime = 0f;
            lastEvaluatedTime = float.NaN;
            Evaluate(currentTime);
        }
        else
        {
#if UNITY_EDITOR
            EditorApplication.update -= EditorTick;
            EditorApplication.update += EditorTick;
            lastEditorTime = EditorApplication.timeSinceStartup;
            if (previewInEditMode)
            {
                lastEvaluatedTime = float.NaN;
                Evaluate(currentTime);
            }
#endif
        }
    }

    private void OnDisable()
    {
#if UNITY_EDITOR
        isPlayingInEditor = false;
        EditorApplication.update -= EditorTick;
#endif
        if (!Application.isPlaying)
        {
            ClearEditModeBlocks();
            RestoreAllRenderersVisible();
        }
    }

    private void OnDestroy()
    {
        CleanupRuntimeMaterials();
    }

    private void OnValidate()
    {
        totalDuration = Mathf.Max(totalDuration, 0.2f);
        currentTime = Mathf.Clamp(currentTime, 0f, totalDuration);
        lastEvaluatedTime = float.NaN;

        if (!isActiveAndEnabled) return;

        if (Application.isPlaying)
        {
            Evaluate(currentTime);
        }
        else
        {
            if (previewInEditMode) Evaluate(currentTime);
            else
            {
                ClearEditModeBlocks();
                RestoreAllRenderersVisible();
            }
        }
    }

    private void Update()
    {
        if (!Application.isPlaying) return;

        if (isPlayingRuntime)
        {
            AdvanceTime(Time.deltaTime * playbackSpeed);
            Evaluate(currentTime);
        }
    }

    private void LateUpdate()
    {
        // 支持 Timeline / Animation 在外部直接驱动 currentTime（仅当时间变化时刷新，避免暂停/结束后每帧重复提交）
        if (Application.isPlaying && !isPlayingRuntime && !Mathf.Approximately(currentTime, lastEvaluatedTime))
        {
            Evaluate(currentTime);
        }
    }

    public void Play()
    {
        if (Application.isPlaying)
        {
            isPlayingRuntime = true;
        }
#if UNITY_EDITOR
        else
        {
            previewInEditMode = true;
            isPlayingInEditor = true;
            lastEditorTime = EditorApplication.timeSinceStartup;
        }
#endif
    }

    public void Pause()
    {
        if (Application.isPlaying) isPlayingRuntime = false;
#if UNITY_EDITOR
        else isPlayingInEditor = false;
#endif
    }

    public void Replay()
    {
        currentTime = 0f;
        Evaluate(0f);
        Play();
    }

    public void SetNormalizedTime(float normalized01)
    {
        currentTime = Mathf.Clamp01(normalized01) * totalDuration;
        Evaluate(currentTime);
    }

    public bool IsPlayingNow
    {
        get
        {
            if (Application.isPlaying) return isPlayingRuntime;
#if UNITY_EDITOR
            return isPlayingInEditor;
#else
            return false;
#endif
        }
    }

    private void AdvanceTime(float dt)
    {
        currentTime += dt;
        if (currentTime > totalDuration)
        {
            if (loop)
            {
                currentTime %= totalDuration;
            }
            else
            {
                currentTime = totalDuration;
                Pause();
            }
        }
    }

    public void Evaluate(float timeSec)
    {
        if (tracks == null) return;
        lastEvaluatedTime = timeSec;

        int trackCount = tracks.Count;
        bool useRuntimeMat = Application.isPlaying;
        if (useRuntimeMat)
        {
            if (trackRuntimeMats == null || trackRuntimeMats.Length != trackCount)
            {
                PrepareRuntimeMaterials();
            }
        }
        else if (editMpb == null)
        {
            editMpb = new MaterialPropertyBlock();
        }

        for (int i = 0; i < trackCount; i++)
        {
            LayerTrack track = tracks[i];
            if (track == null || track.targetRenderer == null) continue;

            if (!track.enabled)
            {
                if (track.targetRenderer.enabled) track.targetRenderer.enabled = false;
                continue;
            }

            float span = Mathf.Max(track.endTime - track.startTime, 0.0001f);
            bool inWindow = timeSec >= track.startTime && timeSec <= track.endTime;

            if (track.hideOutsideWindow)
            {
                if (track.targetRenderer.enabled != inWindow)
                {
                    track.targetRenderer.enabled = inWindow;
                }
                if (!inWindow) continue;
            }
            else if (!track.targetRenderer.enabled)
            {
                track.targetRenderer.enabled = true;
            }

            float u = Mathf.Clamp01((timeSec - track.startTime) / span);
            float val = track.valueCurve != null ? track.valueCurve.Evaluate(u) : u;

            if (useRuntimeMat)
            {
                Material mat = ReferenceEquals(cachedRenderers[i], track.targetRenderer)
                    ? trackRuntimeMats[i]
                    : CacheTrackRuntimeMaterial(i, track.targetRenderer);
                if (mat == null) continue;
                ApplyTrackToMaterial(mat, track, val, ref cachedEndFadeOut[i]);
            }
            else
            {
                editMpb.Clear();
                ApplyTrackToBlock(editMpb, track, val);
                track.targetRenderer.SetPropertyBlock(editMpb);
            }
        }
    }

    private static void ApplyTrackToMaterial(Material mat, LayerTrack track, float val, ref float lastFadeOut)
    {
        switch (track.kind)
        {
            case LayerKind.ChargeFlash:
                mat.SetFloat(IdCharge, Mathf.Max(0f, val));
                break;

            case LayerKind.OuterPurpleMist:
                mat.SetFloat(IdBurstProgress, Mathf.Clamp01(val));
                break;

            case LayerKind.HollowStarImplosion:
            case LayerKind.BurstLightBeams:
                mat.SetFloat(IdProgress, Mathf.Clamp01(val));
                if (track.overrideEndFadeOut > 0f && !Mathf.Approximately(track.overrideEndFadeOut, lastFadeOut))
                {
                    mat.SetFloat(IdEndFadeOut, track.overrideEndFadeOut);
                    lastFadeOut = track.overrideEndFadeOut;
                }
                break;

            case LayerKind.BurstShockwaveRing:
            case LayerKind.BurstImplosionParticles:
            case LayerKind.BurstRedSquareParticles:
            case LayerKind.BurstEnergyCrackles:
                mat.SetFloat(IdProgress, Mathf.Clamp01(val));
                break;
        }
    }

    private static void ApplyTrackToBlock(MaterialPropertyBlock mpb, LayerTrack track, float val)
    {
        switch (track.kind)
        {
            case LayerKind.ChargeFlash:
                mpb.SetFloat(IdCharge, Mathf.Max(0f, val));
                break;

            case LayerKind.OuterPurpleMist:
                mpb.SetFloat(IdBurstProgress, Mathf.Clamp01(val));
                break;

            case LayerKind.HollowStarImplosion:
            case LayerKind.BurstLightBeams:
                mpb.SetFloat(IdProgress, Mathf.Clamp01(val));
                if (track.overrideEndFadeOut > 0f) mpb.SetFloat(IdEndFadeOut, track.overrideEndFadeOut);
                break;

            case LayerKind.BurstShockwaveRing:
            case LayerKind.BurstImplosionParticles:
            case LayerKind.BurstRedSquareParticles:
            case LayerKind.BurstEnergyCrackles:
                mpb.SetFloat(IdProgress, Mathf.Clamp01(val));
                break;
        }
    }

    private void PrepareRuntimeMaterials()
    {
        int count = tracks != null ? tracks.Count : 0;
        cachedRenderers = new Renderer[count];
        trackRuntimeMats = new Material[count];
        cachedEndFadeOut = new float[count];

        for (int i = 0; i < count; i++)
        {
            cachedEndFadeOut[i] = -1f;
            LayerTrack track = tracks[i];
            if (track != null && track.targetRenderer != null)
            {
                CacheTrackRuntimeMaterial(i, track.targetRenderer);
            }
        }
    }

    private Material CacheTrackRuntimeMaterial(int index, Renderer r)
    {
        Material mat = GetOrCreateRuntimeMaterial(r);
        cachedRenderers[index] = r;
        trackRuntimeMats[index] = mat;
        cachedEndFadeOut[index] = -1f;
        return mat;
    }

    private Material GetOrCreateRuntimeMaterial(Renderer r)
    {
        if (runtimeMaterials.TryGetValue(r, out Material existing) && existing != null)
        {
            return existing;
        }

        Material src = r.sharedMaterial;
        if (src == null) return null;

        originalSharedMaterials[r] = src;
        Material inst = new Material(src)
        {
            name = src.name + " (SRP_RuntimeInstance)"
        };
        r.SetPropertyBlock(null);
        r.sharedMaterial = inst;
        runtimeMaterials[r] = inst;
        return inst;
    }

    private void CleanupRuntimeMaterials()
    {
        foreach (var kv in originalSharedMaterials)
        {
            if (kv.Key != null && kv.Value != null)
            {
                kv.Key.sharedMaterial = kv.Value;
            }
        }
        originalSharedMaterials.Clear();

        foreach (var kv in runtimeMaterials)
        {
            if (kv.Value != null)
            {
                if (Application.isPlaying) Destroy(kv.Value);
                else DestroyImmediate(kv.Value);
            }
        }
        runtimeMaterials.Clear();
        cachedRenderers = null;
        trackRuntimeMats = null;
        cachedEndFadeOut = null;
    }

    private void ClearEditModeBlocks()
    {
        if (tracks == null) return;
        for (int i = 0; i < tracks.Count; i++)
        {
            var r = tracks[i]?.targetRenderer;
            if (r != null) r.SetPropertyBlock(null);
        }
    }

    private void RestoreAllRenderersVisible()
    {
        if (tracks == null) return;
        for (int i = 0; i < tracks.Count; i++)
        {
            var r = tracks[i]?.targetRenderer;
            if (r != null) r.enabled = true;
        }
    }

    /// <summary>
    /// 按星铁大招“蓄力汇入 -> 星芒急刹收束 -> 满爆扩散 -> 丝滑收尾”节奏生成默认 8 轨配置。
    /// </summary>
    public void BuildDefaultTracks()
    {
        totalDuration = 2.4f;
        tracks = new List<LayerTrack>
        {
            new LayerTrack
            {
                label = "1. 中心蓄力闪光 (ChargeFlash)",
                kind = LayerKind.ChargeFlash,
                startTime = 0.00f,
                endTime = 1.56f,
                hideOutsideWindow = true,
                valueCurve = new AnimationCurve(
                    new Keyframe(0.00f, 0.00f),
                    new Keyframe(0.38f, 0.72f),
                    new Keyframe(0.47f, 1.38f),
                    new Keyframe(0.68f, 1.15f),
                    new Keyframe(1.00f, 0.00f)
                )
            },
            new LayerTrack
            {
                label = "2. 多股白色流光粒子吸入 (ImplosionParticles)",
                kind = LayerKind.BurstImplosionParticles,
                startTime = 0.00f,
                endTime = 0.86f,
                hideOutsideWindow = true,
                valueCurve = new AnimationCurve(
                    new Keyframe(0.00f, 0.00f, 0.4f, 0.4f),
                    new Keyframe(0.75f, 0.68f, 1.1f, 1.1f),
                    new Keyframe(1.00f, 1.00f, 1.6f, 1.6f)
                )
            },
            new LayerTrack
            {
                label = "3. 红色渐变方片碎粉湮灭 (RedSquareParticles)",
                kind = LayerKind.BurstRedSquareParticles,
                startTime = 0.00f,
                endTime = 0.88f,
                hideOutsideWindow = true,
                valueCurve = new AnimationCurve(
                    new Keyframe(0.00f, 0.00f, 0.5f, 0.5f),
                    new Keyframe(0.76f, 0.72f, 1.0f, 1.0f),
                    new Keyframe(1.00f, 1.00f, 1.5f, 1.5f)
                )
            },
            new LayerTrack
            {
                label = "4. 能量暴乱杂线电弧 (EnergyCrackles)",
                kind = LayerKind.BurstEnergyCrackles,
                startTime = 0.00f,
                endTime = 0.90f,
                hideOutsideWindow = true,
                valueCurve = AnimationCurve.Linear(0f, 0f, 1f, 1f)
            },
            new LayerTrack
            {
                label = "5. 镂空星芒急刹收束 (HollowStarImplosion)",
                kind = LayerKind.HollowStarImplosion,
                startTime = 0.73f,
                endTime = 1.97f,
                hideOutsideWindow = true,
                overrideEndFadeOut = 0.18f,
                valueCurve = new AnimationCurve(
                    new Keyframe(0.00f, 0.00f, 2.2f, 2.2f),
                    new Keyframe(0.28f, 0.78f, 0.35f, 0.35f),
                    new Keyframe(0.78f, 0.82f, 0.15f, 0.15f),
                    new Keyframe(1.00f, 1.00f, 1.0f, 1.0f)
                )
            },
            new LayerTrack
            {
                label = "6. 放射体积光束 6~8束 (LightBeams)",
                kind = LayerKind.BurstLightBeams,
                startTime = 0.70f,
                endTime = 1.61f,
                hideOutsideWindow = true,
                overrideEndFadeOut = 0.24f,
                valueCurve = new AnimationCurve(
                    new Keyframe(0.00f, 0.00f),
                    new Keyframe(0.16f, 0.32f),
                    new Keyframe(0.45f, 0.76f),
                    new Keyframe(0.75f, 0.78f),
                    new Keyframe(1.00f, 1.00f)
                )
            },
            new LayerTrack
            {
                label = "7. 偏心冲击波圆环扩出全屏 (ShockwaveRing)",
                kind = LayerKind.BurstShockwaveRing,
                startTime = 0.99f,
                endTime = 2.40f,
                hideOutsideWindow = true,
                valueCurve = AnimationCurve.Linear(0f, 0f, 1f, 1f)
            },
            new LayerTrack
            {
                label = "8. 外层全屏紫洋红氛围雾 (OuterPurpleMist)",
                kind = LayerKind.OuterPurpleMist,
                startTime = 0.00f,
                endTime = 1.53f,
                hideOutsideWindow = true,
                valueCurve = new AnimationCurve(
                    new Keyframe(0.00f, 0.00f),
                    new Keyframe(0.42f, 0.30f),
                    new Keyframe(0.50f, 1.00f),
                    new Keyframe(0.74f, 0.96f),
                    new Keyframe(1.00f, 0.00f)
                )
            }
        };
    }

    /// <summary>
    /// 自动扫描当前物体及子物体上的 Renderer，按 Shader 名称精准绑定到对应轨道。
    /// </summary>
    public void AutoBindChildren()
    {
        if (tracks == null || tracks.Count == 0) BuildDefaultTracks();

        var renderers = GetComponentsInChildren<Renderer>(includeInactive: true);
        for (int rIdx = 0; rIdx < renderers.Length; rIdx++)
        {
            Renderer r = renderers[rIdx];
            if (r == null || r.sharedMaterial == null || r.sharedMaterial.shader == null) continue;

            string shaderName = r.sharedMaterial.shader.name;
            if (!TryMapShaderToKind(shaderName, out LayerKind kind)) continue;

            for (int tIdx = 0; tIdx < tracks.Count; tIdx++)
            {
                if (tracks[tIdx].kind == kind && tracks[tIdx].targetRenderer == null)
                {
                    tracks[tIdx].targetRenderer = r;
                    break;
                }
            }
        }
    }

    private static bool TryMapShaderToKind(string shaderName, out LayerKind kind)
    {
        if (shaderName.IndexOf("ChargeFlash", StringComparison.OrdinalIgnoreCase) >= 0) { kind = LayerKind.ChargeFlash; return true; }
        if (shaderName.IndexOf("OuterPurpleMist", StringComparison.OrdinalIgnoreCase) >= 0) { kind = LayerKind.OuterPurpleMist; return true; }
        if (shaderName.IndexOf("HollowStarImplosion", StringComparison.OrdinalIgnoreCase) >= 0) { kind = LayerKind.HollowStarImplosion; return true; }
        if (shaderName.IndexOf("BurstShockwaveRing", StringComparison.OrdinalIgnoreCase) >= 0) { kind = LayerKind.BurstShockwaveRing; return true; }
        if (shaderName.IndexOf("BurstLightBeams", StringComparison.OrdinalIgnoreCase) >= 0) { kind = LayerKind.BurstLightBeams; return true; }
        if (shaderName.IndexOf("BurstImplosionParticles", StringComparison.OrdinalIgnoreCase) >= 0) { kind = LayerKind.BurstImplosionParticles; return true; }
        if (shaderName.IndexOf("BurstRedSquareParticles", StringComparison.OrdinalIgnoreCase) >= 0) { kind = LayerKind.BurstRedSquareParticles; return true; }
        if (shaderName.IndexOf("BurstEnergyCrackles", StringComparison.OrdinalIgnoreCase) >= 0) { kind = LayerKind.BurstEnergyCrackles; return true; }
        kind = default;
        return false;
    }

#if UNITY_EDITOR
    private void EditorTick()
    {
        if (Application.isPlaying || !isPlayingInEditor || !previewInEditMode) return;

        double now = EditorApplication.timeSinceStartup;
        float dt = Mathf.Clamp((float)(now - lastEditorTime), 0f, 0.05f);
        lastEditorTime = now;

        AdvanceTime(dt * playbackSpeed);
        Evaluate(currentTime);
        SceneView.RepaintAll();
    }
#endif
}
