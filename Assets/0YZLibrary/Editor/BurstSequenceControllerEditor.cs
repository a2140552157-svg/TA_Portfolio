#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(BurstSequenceController))]
public sealed class BurstSequenceControllerEditor : Editor
{
    public override void OnInspectorGUI()
    {
        var ctrl = (BurstSequenceController)target;

        EditorGUILayout.Space(4);
        EditorGUILayout.LabelField("连贯动作实时预览（编辑模式不污染 .mat / 运行时 100% SRP Batcher）", EditorStyles.boldLabel);

        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button(ctrl.IsPlayingNow ? "暂停 Pause" : "播放 Play", GUILayout.Height(26)))
            {
                if (ctrl.IsPlayingNow) ctrl.Pause();
                else ctrl.Play();
            }
            if (GUILayout.Button("重播 Replay", GUILayout.Height(26)))
            {
                ctrl.Replay();
            }
            if (GUILayout.Button(Mathf.Approximately(ctrl.playbackSpeed, 0.25f) ? "恢复 1.0x" : "0.25x 慢放", GUILayout.Height(26)))
            {
                Undo.RecordObject(ctrl, "Toggle Slow Motion");
                ctrl.playbackSpeed = Mathf.Approximately(ctrl.playbackSpeed, 0.25f) ? 1.0f : 0.25f;
                EditorUtility.SetDirty(ctrl);
            }
        }

        EditorGUI.BeginChangeCheck();
        float newTime = EditorGUILayout.Slider("时间轴拖拽 (s)", ctrl.currentTime, 0f, ctrl.totalDuration);
        if (EditorGUI.EndChangeCheck())
        {
            Undo.RecordObject(ctrl, "Scrub Burst Sequence Time");
            ctrl.Pause();
            ctrl.previewInEditMode = true;
            ctrl.currentTime = newTime;
            ctrl.Evaluate(newTime);
            SceneView.RepaintAll();
        }

        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("自动绑定子物体 (Auto Bind)"))
            {
                Undo.RecordObject(ctrl, "Auto Bind Burst Layers");
                ctrl.AutoBindChildren();
                ctrl.Evaluate(ctrl.currentTime);
                EditorUtility.SetDirty(ctrl);
                SceneView.RepaintAll();
            }
            if (GUILayout.Button("重置星铁默认卡点节奏"))
            {
                Undo.RecordObject(ctrl, "Reset Burst Default Tracks");
                ctrl.BuildDefaultTracks();
                ctrl.AutoBindChildren();
                ctrl.Evaluate(ctrl.currentTime);
                EditorUtility.SetDirty(ctrl);
                SceneView.RepaintAll();
            }
        }

        EditorGUILayout.Space(6);
        DrawDefaultInspector();

        if (ctrl.IsPlayingNow)
        {
            Repaint();
        }
    }
}
#endif
