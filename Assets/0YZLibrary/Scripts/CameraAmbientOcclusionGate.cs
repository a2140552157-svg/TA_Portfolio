using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

[DisallowMultipleComponent, RequireComponent(typeof(Camera))]
public sealed class CameraAmbientOcclusionGate : MonoBehaviour
{
    [SerializeField, InspectorName("SSAO Renderer Feature")] private ScriptableRendererFeature ssao;
    [SerializeField, InspectorName("无需自身接触阴影的平面")] private Renderer flatBackdrop;
    [SerializeField, Min(0f), InspectorName("SSAO 衰减深度")] private float falloff = 100f;

    private Camera targetCamera;
    private Renderer[] sceneRenderers;
    private ScriptableRendererFeature suspendedFeature;
    private readonly Plane[] frustum = new Plane[6];
    private readonly List<Material> materials = new List<Material>();

    private void OnEnable()
    {
        targetCamera = GetComponent<Camera>();
        sceneRenderers = FindObjectsByType<Renderer>(FindObjectsInactive.Include,FindObjectsSortMode.None);
        RenderPipelineManager.beginCameraRendering += BeforeCameraRendering;
        RenderPipelineManager.endCameraRendering += AfterCameraRendering;
    }

    private void OnDisable()
    {
        RenderPipelineManager.beginCameraRendering -= BeforeCameraRendering;
        RenderPipelineManager.endCameraRendering -= AfterCameraRendering;
        RestoreSSAO();
    }

    private void BeforeCameraRendering(ScriptableRenderContext context,Camera camera)
    {
        if (camera != targetCamera || camera.stereoEnabled || ssao == null || !ssao.isActive || HasNearOpaqueGeometry(camera)) return;
        suspendedFeature = ssao;
        suspendedFeature.SetActive(false);
    }

    private void AfterCameraRendering(ScriptableRenderContext context,Camera camera)
    {
        if (camera == targetCamera) RestoreSSAO();
    }

    private void RestoreSSAO()
    {
        if (suspendedFeature != null) suspendedFeature.SetActive(true);
        suspendedFeature = null;
    }

    private bool HasNearOpaqueGeometry(Camera camera)
    {
        if (Terrain.activeTerrain != null) return true;
        GeometryUtility.CalculateFrustumPlanes(camera,frustum);
        Vector3 origin = camera.transform.position, forward = camera.transform.forward;
        Vector3 absForward = new Vector3(Mathf.Abs(forward.x),Mathf.Abs(forward.y),Mathf.Abs(forward.z));
        float depthLimit = falloff + 1f; // 给相邻深度采样与相机抖动保留余量。
        foreach (Renderer renderer in sceneRenderers)
        {
            if (renderer == null || renderer == flatBackdrop || !renderer.enabled || renderer.forceRenderingOff || !renderer.gameObject.activeInHierarchy) continue;
            if ((camera.cullingMask & (1 << renderer.gameObject.layer)) == 0 || renderer.shadowCastingMode == ShadowCastingMode.ShadowsOnly) continue;
            Bounds bounds = renderer.bounds;
            float nearestDepth = Vector3.Dot(bounds.center - origin,forward) - Vector3.Dot(bounds.extents,absForward);
            if (nearestDepth > depthLimit || !GeometryUtility.TestPlanesAABB(frustum,bounds)) continue;
            renderer.GetSharedMaterials(materials);
            foreach (Material material in materials)
                if (material != null && material.renderQueue <= (int)RenderQueue.GeometryLast) return true;
        }
        return false;
    }
}
