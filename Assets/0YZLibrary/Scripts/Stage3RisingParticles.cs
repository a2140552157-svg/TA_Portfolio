using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

internal sealed class Stage3RisingParticles
{
    readonly string objectName;
    readonly int renderQueueOffset;
    public Stage3RisingParticles(string name = "Stage3_RisingParticles", int renderQueueOffset = 0)
    {
        objectName = string.IsNullOrEmpty(name) ? "Stage3_RisingParticles" : name;
        this.renderQueueOffset = renderQueueOffset;
    }

    internal struct Config
    {
        public int particleCount;
        public int particleSeed;
        public Vector3 originOffset;
        public float visibleRatio;
        public float rockRatio;
        public Vector4 transition;
        public Vector2 rockDepth;
        public Vector2 starDepth;
        public float rockSpreadX;
        public float rockHeight;
        public float starSpreadX;
        public float starHeight;
        public float rockSpeed;
        public float starSpeed;
        public float outwardDrift;
        public float swayAmp;
        public float rockSize;
        public float rockSpin;
        public float rockRimStrength;
        public float rockOpacity;
        public float starSize;
        public float starCrossRatio;
        public float starDiamondRatio;
        public float starTwinkle;
        public float sparkStretch;
        public float starBrightness;
        public float softDepth;
        public float nearFade;
        public Color rockShadowColor;
        public Color rockLitColor;
        public Color rockRimColor;
        public Color starCoreColor;
        public Color starOuterColor;
        public Color sparkColor;
        public bool useDirectTravel;
        public float rockTravel, starTravel;
        public float rockSizeRandom, starSizeRandom, speedRandom, heightRandom;
        public float risePower;
        public Vector4 travelSplit; // 第四镜贡献的碎石、星点行程，以及两镜各自的随机速度幅度
        public bool windMode;
        public float pitchDeg;
        public Vector2 windStartRadius; // x=风口最小半径, y=风口最大半径
        public Vector2 windEndRadius;   // x=吹近横向散开, y=吹近纵向散开
        public float windArcAngleDeg;   // 径向扇面角度（°）
        public float windAccelPower;    // 吹近加速幂次
        public float windEndZ;          // 冲过镜头终点纵深（负值表示掠过屏幕）
        public float windFadeIn;        // 第四镜淡入权重（lookPb）
    }

    GameObject root;
    Mesh mesh;
    Material mat;
    int builtCount, builtSeed;
    bool builtWindMode;
    float cachedRisePower;
    static readonly int TravelPhaseId = Shader.PropertyToID("_TravelPhase");
    static readonly int TravelSplitId = Shader.PropertyToID("_TravelSplit");
    static readonly int TimeId = Shader.PropertyToID("_ParticleTime");
    static readonly int VariationParamsId = Shader.PropertyToID("_VariationParams");
    static readonly int WindModeId = Shader.PropertyToID("_WindMode");
    static readonly int WindShapeId = Shader.PropertyToID("_WindShape");
    static readonly int WindFlowId = Shader.PropertyToID("_WindFlow");
    static readonly int ProgressId = Shader.PropertyToID("_Progress");
    static readonly int VisibleRatioId = Shader.PropertyToID("_VisibleRatio");
    static readonly int RockRatioId = Shader.PropertyToID("_RockRatio");
    static readonly int Stage4TransitionId = Shader.PropertyToID("_Stage4Transition");
    static readonly int DepthRangeId = Shader.PropertyToID("_DepthRange");
    static readonly int SpreadAndHeightId = Shader.PropertyToID("_SpreadAndHeight");
    static readonly int MotionParamsId = Shader.PropertyToID("_MotionParams");
    static readonly int RockParamsId = Shader.PropertyToID("_RockParams");
    static readonly int StarParamsId = Shader.PropertyToID("_StarParams");
    static readonly int StarExtraId = Shader.PropertyToID("_StarExtra");
    static readonly int RockShadowColorId = Shader.PropertyToID("_RockShadowColor");
    static readonly int RockLitColorId = Shader.PropertyToID("_RockLitColor");
    static readonly int RockRimColorId = Shader.PropertyToID("_RockRimColor");
    static readonly int StarCoreColorId = Shader.PropertyToID("_StarCoreColor");
    static readonly int StarOuterColorId = Shader.PropertyToID("_StarOuterColor");
    static readonly int SparkColorId = Shader.PropertyToID("_SparkColor");
    readonly Stage3MaterialState properties = new Stage3MaterialState();
    public bool IsVisible => root && root.activeSelf;

    public void Update(MonoBehaviour host, Camera cam, Vector3 stablePos, Vector3 horizFwd, float groundY, float time, float progress, in Config cfg)
    {
        if (!root)
        {
            var shader = Resources.Load<Shader>("Stage3RisingParticles");
            if (!shader || !shader.isSupported) return;
            root = new GameObject(objectName) { hideFlags = HideFlags.HideAndDontSave, layer = host.gameObject.layer };
            if (host.gameObject.scene != root.scene) SceneManager.MoveGameObjectToScene(root, host.gameObject.scene);
            mat = new Material(shader) { hideFlags = HideFlags.HideAndDontSave };
            properties.Bind(mat);
            if (renderQueueOffset != 0) mat.renderQueue = shader.renderQueue + renderQueueOffset;
            root.AddComponent<MeshFilter>();
            var renderer = root.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = mat;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            renderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
        }
        int count = Mathf.Clamp(cfg.particleCount, 40, 3600);
        if (!mesh || count != builtCount || cfg.particleSeed != builtSeed || builtWindMode != cfg.windMode)
        {
            builtCount = count;
            builtSeed = cfg.particleSeed;
            builtWindMode = cfg.windMode;
            float boundsSize = cfg.windMode ? 600f : 260f;
            mesh = BurstImplosionParticles.BuildQuadMesh(mesh, count, builtSeed, boundsSize, objectName + "_Mesh");
            mesh.hideFlags = HideFlags.HideAndDontSave;
            root.GetComponent<MeshFilter>().sharedMesh = mesh;
        }
        var rotation = Quaternion.LookRotation(horizFwd, Vector3.up);
        if (!cfg.windMode) stablePos.y = groundY;
        else if (cfg.pitchDeg != 0f) rotation *= Quaternion.Euler(cfg.pitchDeg, 0f, 0f);
        root.transform.SetPositionAndRotation(stablePos + rotation * cfg.originOffset, rotation);
        if (!root.activeSelf) root.SetActive(true);
        SetFlowTime(time);
        cachedRisePower = cfg.risePower;
        properties.SetVector(TravelPhaseId, new Vector4(cfg.rockTravel, cfg.starTravel, cfg.useDirectTravel ? 1f : 0f, cfg.risePower));
        properties.SetVector(VariationParamsId, new Vector4(cfg.rockSizeRandom, cfg.starSizeRandom, cfg.speedRandom, cfg.heightRandom));
        if (cfg.useDirectTravel) properties.SetVector(TravelSplitId, cfg.travelSplit);
        properties.SetFloat(WindModeId, cfg.windMode ? 1f : 0f);
        if (cfg.windMode)
        {
            properties.SetVector(WindShapeId, new Vector4(cfg.windStartRadius.x, cfg.windStartRadius.y, cfg.windEndRadius.x, cfg.windEndRadius.y));
            properties.SetVector(WindFlowId, new Vector4(cfg.windArcAngleDeg * Mathf.Deg2Rad, Mathf.Max(0.5f, cfg.windAccelPower), cfg.windEndZ, Mathf.Clamp01(cfg.windFadeIn)));
        }
        properties.SetFloat(ProgressId, progress);
        properties.SetFloat(VisibleRatioId, cfg.visibleRatio);
        properties.SetFloat(RockRatioId, cfg.rockRatio);
        properties.SetVector(Stage4TransitionId, cfg.transition);
        Vector2 rock = cfg.rockDepth, star = cfg.starDepth;
        properties.SetVector(DepthRangeId, new Vector4(rock.x, rock.y, star.x, star.y));
        properties.SetVector(SpreadAndHeightId, new Vector4(cfg.rockSpreadX, cfg.rockHeight, cfg.starSpreadX, cfg.starHeight));
        properties.SetVector(MotionParamsId, new Vector4(cfg.rockSpeed, cfg.starSpeed, cfg.outwardDrift, cfg.swayAmp));
        properties.SetVector(RockParamsId, new Vector4(cfg.rockSize, cfg.rockSpin, cfg.rockRimStrength, cfg.rockOpacity));
        properties.SetVector(StarParamsId, new Vector4(cfg.starSize, cfg.starCrossRatio, cfg.starDiamondRatio, cfg.starTwinkle));
        properties.SetVector(StarExtraId, new Vector4(cfg.sparkStretch, cfg.starBrightness, cfg.softDepth, cfg.nearFade));
        properties.SetColor(RockShadowColorId, cfg.rockShadowColor);
        properties.SetColor(RockLitColorId, cfg.rockLitColor);
        properties.SetColor(RockRimColorId, cfg.rockRimColor);
        properties.SetColor(StarCoreColorId, cfg.starCoreColor);
        properties.SetColor(StarOuterColorId, cfg.starOuterColor);
        properties.SetColor(SparkColorId, cfg.sparkColor);
    }

    public void SetFlowTime(float time) { if (mat) properties.SetFloat(TimeId, time); }

    public void SetFlowTime(float time, float rockTravel, float starTravel, Vector4 travelSplit = default)
    {
        if (!mat) return;
        properties.SetVector(TravelSplitId, travelSplit);
        properties.SetFloat(TimeId, time);
        properties.SetVector(TravelPhaseId, new Vector4(rockTravel, starTravel, 1f, cachedRisePower));
    }
    public void Hide() { if (IsVisible) root.SetActive(false); }

    static void Release(Object item)
    {
        if (!item) return;
        if (Application.isPlaying) Object.Destroy(item);
        else Object.DestroyImmediate(item);
    }

    public void Dispose()
    {
        Hide();
        Release(root);
        Release(mesh);
        Release(mat);
        root = null;
        mesh = null;
        mat = null;
        properties.Bind(null);
    }
}
