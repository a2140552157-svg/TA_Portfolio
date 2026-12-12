#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

internal static class BurstCameraTools
{
    [MenuItem("Tools/恢复相机默认位置")]
    private static void RestoreDefaultCamera()
    {
        var ctrl = BurstSequenceTimelineWindow.ResolveController();
        Camera cam = ctrl != null ? ctrl.cameraCutPullback?.targetCamera : null;
        if (cam == null && ctrl != null) cam = ctrl.cameraRecoil?.targetCamera;
        if (cam == null) cam = Camera.main;
        if (cam == null || cam.cameraType != CameraType.Game)
        {
            Debug.LogWarning("未找到游戏相机，请指定切镜相机或设置 MainCamera 标签。",ctrl);
            return;
        }
        if (ctrl != null)
        {
            ctrl.Pause();
            ctrl.RestoreCameraRecoil(); // 先清除预览增量，避免下次刷新时从默认机位再扣一次。
            ctrl.RefreshStage2Rain();
        }
        Transform camTf = cam.transform;
        Undo.RecordObject(camTf,"恢复相机默认位置");
        camTf.localPosition = new Vector3(170.88f,19.2f,18.4f);
        camTf.localRotation = Quaternion.Euler(-84.479f,148.603f,0.809f);
        camTf.localScale = Vector3.one;
        if (PrefabUtility.IsPartOfPrefabInstance(camTf)) PrefabUtility.RecordPrefabInstancePropertyModifications(camTf);
        SceneView.RepaintAll();
        EditorApplication.QueuePlayerLoopUpdate();
    }
}
#endif
