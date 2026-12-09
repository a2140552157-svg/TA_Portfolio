#if UNITY_EDITOR
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// 编辑器非破坏性引导器：首次检测到 Overview Scene Normal 中的「陨石」根物体时自动挂载屏幕空间对齐组件，
/// 无需直接修改 .unity 文本（避免冲掉编辑器未保存改动），并支持菜单一键重新对齐与选中调参。
/// </summary>
[InitializeOnLoad]
public static class CloudEyeScreenSpaceMeteorBootstrap
{
    private const string TargetSceneName = "Overview Scene Normal";
    private const string TargetMeteorName = "陨石";
    private const string AutoAttachDoneKey = "TA_Portfolio.CloudEyeScreenSpaceMeteor.AutoAttached.v1";

    static CloudEyeScreenSpaceMeteorBootstrap()
    {
        EditorApplication.delayCall += TryAutoAttachOnce;
        EditorSceneManager.sceneOpened += OnSceneOpened;
    }

    private static void OnSceneOpened(Scene scene, OpenSceneMode mode)
    {
        EditorApplication.delayCall += TryAutoAttachOnce;
    }

    private static void TryAutoAttachOnce()
    {
        if (Application.isPlaying || EditorApplication.isPlayingOrWillChangePlaymode) return;
        if (EditorPrefs.GetBool(AutoAttachDoneKey, false)) return;

        if (AttachAndAlignMeteor(selectInHierarchy: false, recordUndo: true))
        {
            EditorPrefs.SetBool(AutoAttachDoneKey, true);
        }
    }

    [MenuItem("Tools/陨石居中对齐到云洞")]
    public static void MenuAttachAndAlignMeteor()
    {
        if (!AttachAndAlignMeteor(selectInHierarchy: true, recordUndo: !Application.isPlaying))
        {
            Debug.LogWarning($"[CloudEyeScreenSpaceMeteor] 未在当前活动场景的根物体中找到名为「{TargetMeteorName}」的网格物体。");
        }
    }

    private static bool AttachAndAlignMeteor(bool selectInHierarchy, bool recordUndo)
    {
        Scene scene = SceneManager.GetActiveScene();
        if (!scene.IsValid() || scene.name != TargetSceneName) return false;

        GameObject meteorObj = null;
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            if (root != null && root.name == TargetMeteorName && root.GetComponent<ParticleSystem>() == null)
            {
                meteorObj = root;
                break;
            }
        }
        if (meteorObj == null) return false;

        if (!meteorObj.activeSelf)
        {
            if (recordUndo) Undo.RecordObject(meteorObj, "激活云洞陨石");
            meteorObj.SetActive(true);
        }

        CloudEyeScreenSpaceMeteor ctrl = meteorObj.GetComponent<CloudEyeScreenSpaceMeteor>();
        if (ctrl == null)
        {
            ctrl = recordUndo
                ? Undo.AddComponent<CloudEyeScreenSpaceMeteor>(meteorObj)
                : meteorObj.AddComponent<CloudEyeScreenSpaceMeteor>();
        }

        ctrl.ApplyScreenSpacePlacement(forceRefreshBounds: true);

        if (selectInHierarchy)
        {
            Selection.activeGameObject = meteorObj;
            EditorGUIUtility.PingObject(meteorObj);
        }

        EditorApplication.QueuePlayerLoopUpdate();
        SceneView.RepaintAll();
        return true;
    }
}
#endif
