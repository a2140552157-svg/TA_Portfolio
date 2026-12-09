using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(MeteorSecondaryFragments))]
public sealed class MeteorSecondaryFragmentsEditor : Editor
{
    public override bool RequiresConstantRepaint() => Application.isPlaying;

    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();

        MeteorSecondaryFragments comp = (MeteorSecondaryFragments)target;
        EditorGUILayout.Space(8f);

        int distInt = Mathf.RoundToInt(comp.CurrentCameraDistance);
        string lodLabel = comp.CurrentLodLevel switch
        {
            0 => "LOD 0（全效：C++ 原生火球/波浪拖尾 + 焦黑碎岩火星）",
            1 => "LOD 1（中景：降发射率 + 稀疏拖尾节点 + 减量碎岩）",
            2 => "LOD 2（远景：零贴图纯解析拖尾，停发碎岩省 1 DC）",
            _ => "LOD 3（已距离剔除，0 Draw Call）"
        };

        string info =
            $"当前分级：{lodLabel}\n" +
            $"实时视距：{distInt} m　　Draw Call：{comp.ActiveDrawCalls}（零 C# 网格拼装）\n" +
            $"活跃粒子：{comp.ActiveFireballCount} 颗火球 / {comp.ActiveDebrisCount} 片碎岩火星\n" +
            $"提示：原生 WorldSpace 粒子需在 Play 模式点击「开始下落」后拉出真实向上烟火长尾。";
        EditorGUILayout.HelpBox(info, MessageType.Info);

        if (GUILayout.Button("清空并重启次生粒子"))
        {
            comp.ResetAndPrewarm();
            SceneView.RepaintAll();
        }
    }
}
