using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(MeteorBowShock))]
public sealed class MeteorBowShockEditor : Editor
{
    private void OnEnable()
    {
        SceneView.duringSceneGui += OnSceneViewRepaint;
    }

    private void OnDisable()
    {
        SceneView.duringSceneGui -= OnSceneViewRepaint;
    }

    private void OnSceneViewRepaint(SceneView sv)
    {
        Repaint();
    }

    public override bool RequiresConstantRepaint() => Application.isPlaying;

    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();

        MeteorBowShock comp = (MeteorBowShock)target;
        EditorGUILayout.Space(8f);

        string lodTitle;
        string shaderBudget;
        switch (comp.CurrentLodLevel)
        {
            case 0:
                lodTitle = "LOD 0（近景英雄）";
                shaderBudget = "4 层壳体 | 2 噪声 + 深度 | 顶点拍打 ON";
                break;
            case 1:
                lodTitle = "LOD 1（中景精简）";
                shaderBudget = "2 层正面壳 (-50% Overdraw) | 1 噪声 + 深度 | 跳过扰动与拍打";
                break;
            case 2:
                lodTitle = "LOD 2（远景轮廓）";
                shaderBudget = "1 层单壳 (-75% Overdraw) | 0 贴图 0 深度 纯解析 ALU";
                break;
            default:
                lodTitle = "LOD 3（已距离剔除）";
                shaderBudget = "0 Draw Call | 0 GPU/CPU 开销";
                break;
        }

        int distInt = Mathf.RoundToInt(comp.CurrentCameraDistance);
        string nextHint;
        if (!comp.enableLod)
            nextHint = "LOD 未启用";
        else if (comp.forceLodPreview >= 0)
            nextHint = $"已强制锁定 LOD {comp.forceLodPreview}";
        else if (comp.CurrentLodLevel == 0)
            nextHint = $"距 LOD 1 阈值: {comp.lod1Distance:0} m";
        else if (comp.CurrentLodLevel == 1)
            nextHint = $"距 LOD 2 阈值: {comp.lod2Distance:0} m";
        else if (comp.CurrentLodLevel == 2)
            nextHint = comp.cullDistance > comp.lod2Distance + 5f ? $"距剔除阈值: {comp.cullDistance:0} m" : "不剔除";
        else
            nextHint = $"已超过剔除距离 {comp.cullDistance:0} m";

        string status =
            $"当前分级：{lodTitle}\n" +
            $"实时视距：{distInt} m  （{nextHint}）\n" +
            $"网格开销：{comp.CurrentVertexCount} 顶点 / {comp.CurrentTriangleCount} 三角形\n" +
            $"着色预算：{shaderBudget}";
        EditorGUILayout.HelpBox(status, MessageType.Info);

        EditorGUILayout.BeginHorizontal();
        GUILayout.Label("快捷验收预览", GUILayout.Width(82f));
        DrawLodButton(comp, "自动", -1);
        DrawLodButton(comp, "LOD 0", 0);
        DrawLodButton(comp, "LOD 1", 1);
        DrawLodButton(comp, "LOD 2", 2);
        EditorGUILayout.EndHorizontal();
    }

    private void DrawLodButton(MeteorBowShock comp, string label, int value)
    {
        bool selected = comp.forceLodPreview == value;
        Color prev = GUI.backgroundColor;
        if (selected) GUI.backgroundColor = new Color(0.42f, 0.78f, 1f);
        if (GUILayout.Button(label))
        {
            Undo.RecordObject(comp, "Toggle MeteorBowShock LOD Preview");
            comp.forceLodPreview = value;
            comp.RefreshLodNow();
            EditorUtility.SetDirty(comp);
            SceneView.RepaintAll();
            Repaint();
        }
        GUI.backgroundColor = prev;
    }
}
