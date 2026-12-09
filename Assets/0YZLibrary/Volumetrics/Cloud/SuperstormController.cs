using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

/// <summary>
/// 超级风暴场景定位与生命周期控制器（可选组件）：
/// - 挂载到场景任意空物体上即可直接拖拽移动风暴中心 XZ，并在 Scene 视图实时绘制 6 环与漏斗 Gizmo；
/// - 未挂载时，CloudExerRendererFeatureV3 会直接使用 Renderer Asset 上的 SuperstormSettings 默认配置；
/// - 支持 Slides 104–106 的“自动聚拢 → 维持放电 → 消散”周期动画演示。
/// </summary>
[ExecuteAlways]
[DisallowMultipleComponent]
public class SuperstormController : MonoBehaviour
{
    [Header("风暴空间覆盖（覆盖 RendererFeature 的中心与尺寸）")]
    [InspectorName("启用场景物体覆盖")]
    public bool overrideRendererSettings = true;
    [InspectorName("覆盖风暴半径")]
    public bool overrideRadius = false;
    [InspectorName("风暴外半径（米）"), Range(2000f, 60000f)]
    public float radius = 22000f;

    [Header("风暴聚散生命周期（Slides 104–106）")]
    [InspectorName("覆盖成型度 BlendFactor")]
    public bool overrideBlendFactor = false;
    [InspectorName("风暴成型度（0 晴空 → 1 完整）"), Range(0f, 1f)]
    public float blendFactor = 1f;
    [InspectorName("Play 模式下自动循环聚散")]
    public bool animateLifecycle = false;
    [InspectorName("聚拢耗时（秒）"), Min(1f)]
    public float formDuration = 12f;
    [InspectorName("维持耗时（秒）"), Min(1f)]
    public float persistDuration = 20f;
    [InspectorName("消散耗时（秒）"), Min(1f)]
    public float dissipateDuration = 12f;

    [Header("Scene 视图辅助显示")]
    [InspectorName("绘制风暴 6 环与核心 Gizmo")]
    public bool drawGizmos = true;
    [InspectorName("Gizmo 参考云底高度（米）")]
    public float gizmoCloudBottom = 8000f;
    [InspectorName("Gizmo 参考云顶高度（米）")]
    public float gizmoCloudTop = 24000f;
    [InspectorName("一键放置到相机前方的水平距离（米）")]
    public float placeAheadDistance = 12000f;

    private float cycleElapsed;

    private void OnEnable()
    {
        PushOverride();
    }

    private void Update()
    {
        if (Application.isPlaying && animateLifecycle)
        {
            overrideBlendFactor = true;
            float total = Mathf.Max(1f, formDuration + persistDuration + dissipateDuration + 4f);
            cycleElapsed = (cycleElapsed + Time.deltaTime) % total;
            if (cycleElapsed < formDuration)
                blendFactor = Mathf.SmoothStep(0f, 1f, cycleElapsed / formDuration);
            else if (cycleElapsed < formDuration + persistDuration)
                blendFactor = 1f;
            else if (cycleElapsed < formDuration + persistDuration + dissipateDuration)
                blendFactor = 1f - Mathf.SmoothStep(0f, 1f, (cycleElapsed - formDuration - persistDuration) / dissipateDuration);
            else
                blendFactor = 0f;
        }
        PushOverride();
    }

    private void OnDisable()
    {
        ClearOverride();
    }

    private void OnDestroy()
    {
        ClearOverride();
    }

    private void PushOverride()
    {
        if (!overrideRendererSettings)
        {
            ClearOverride();
            return;
        }

        Vector3 p = transform.position;
        CloudExerRendererFeatureV3.ActiveSuperstormOverride = new CloudExerRendererFeatureV3.SuperstormSceneOverride
        {
            active = true,
            centerXZ = new Vector2(p.x, p.z),
            overrideRadius = overrideRadius,
            radius = radius,
            overrideBlendFactor = overrideBlendFactor,
            blendFactor = blendFactor
        };
    }

    private void ClearOverride()
    {
        CloudExerRendererFeatureV3.ActiveSuperstormOverride = default;
    }

    [ContextMenu("放到当前相机前方天空")]
    public void PlaceInFrontOfActiveCamera()
    {
        Camera cam = Camera.main;
#if UNITY_EDITOR
        if (!Application.isPlaying && SceneView.lastActiveSceneView != null && SceneView.lastActiveSceneView.camera != null)
            cam = SceneView.lastActiveSceneView.camera;
#endif
        if (cam == null) return;
        Vector3 fwd = cam.transform.forward;
        fwd.y = 0f;
        if (fwd.sqrMagnitude < 0.0001f) fwd = Vector3.forward;
        fwd.Normalize();
        Vector3 target = cam.transform.position + fwd * placeAheadDistance;
        transform.position = new Vector3(target.x, 0f, target.z);
        PushOverride();
    }

    private void OnDrawGizmos()
    {
        if (!drawGizmos) return;
        Vector3 baseCenter = new Vector3(transform.position.x, gizmoCloudBottom, transform.position.z);
        Vector3 topCenter = new Vector3(transform.position.x, gizmoCloudTop, transform.position.z);
        Vector3 coreCenter = new Vector3(transform.position.x, Mathf.Lerp(gizmoCloudBottom, gizmoCloudTop, 0.48f), transform.position.z);

        // 外圈与 6 个同心旋转环
        Gizmos.color = new Color(1f, 0.35f, 0.2f, 0.75f);
        DrawCircleXZ(baseCenter, radius, 64);

        Gizmos.color = new Color(1f, 0.65f, 0.25f, 0.35f);
        for (int i = 1; i <= 5; i++)
        {
            float rNorm = Mathf.Pow(i / 5f, 1f / 0.72f);
            DrawCircleXZ(baseCenter, radius * rNorm, 48);
        }

        // 顶部砧状云轮廓与涡眼核心发光球
        Gizmos.color = new Color(0.75f, 0.85f, 1f, 0.35f);
        DrawCircleXZ(topCenter, radius * 0.95f, 48);

        Gizmos.color = new Color(1f, 0.25f, 0.1f, 0.85f);
        Gizmos.DrawWireSphere(coreCenter, radius * 0.17f);
        Gizmos.DrawLine(new Vector3(transform.position.x, 0f, transform.position.z), topCenter);
    }

    private static void DrawCircleXZ(Vector3 center, float r, int segments)
    {
        Vector3 prev = center + new Vector3(r, 0f, 0f);
        for (int i = 1; i <= segments; i++)
        {
            float a = (i / (float)segments) * Mathf.PI * 2f;
            Vector3 next = center + new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r);
            Gizmos.DrawLine(prev, next);
            prev = next;
        }
    }
}
