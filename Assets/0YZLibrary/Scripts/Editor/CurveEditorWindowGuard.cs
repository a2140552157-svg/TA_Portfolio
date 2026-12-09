#if UNITY_EDITOR
using System;
using System.Reflection;
using UnityEditor;
using UnityEngine;

/// <summary>
/// 修复 Unity 2022.3 域重载后残留孤立 CurveEditorWindow 导致反复刷屏
/// "Invalid editor window of type: UnityEditor.CurveEditorWindow, title: Curve" 的编辑器问题。
/// 仅清理已脱离宿主 (m_Parent == null) 的僵尸曲线窗，以及在脚本重载前安全关闭临时曲线弹窗，不影响正常编辑曲线。
/// </summary>
[InitializeOnLoad]
internal static class CurveEditorWindowGuard
{
    private static readonly Type CurveWindowType = typeof(EditorWindow).Assembly.GetType("UnityEditor.CurveEditorWindow");
    private static readonly FieldInfo ParentField = typeof(EditorWindow).GetField("m_Parent", BindingFlags.Instance | BindingFlags.NonPublic);

    static CurveEditorWindowGuard()
    {
        CleanupOrphanedCurveWindows();
        AssemblyReloadEvents.beforeAssemblyReload -= OnBeforeAssemblyReload;
        AssemblyReloadEvents.beforeAssemblyReload += OnBeforeAssemblyReload;
    }

    private static void OnBeforeAssemblyReload()
    {
        if (CurveWindowType == null) return;

        UnityEngine.Object[] windows = Resources.FindObjectsOfTypeAll(CurveWindowType);
        for (int i = 0; i < windows.Length; i++)
        {
            if (windows[i] is EditorWindow win && win != null)
            {
                try
                {
                    if (IsOrphaned(win))
                    {
                        UnityEngine.Object.DestroyImmediate(win);
                    }
                    else
                    {
                        win.Close();
                    }
                }
                catch
                {
                    if (win != null)
                    {
                        UnityEngine.Object.DestroyImmediate(win);
                    }
                }
            }
        }
    }

    private static void CleanupOrphanedCurveWindows()
    {
        if (CurveWindowType == null) return;

        UnityEngine.Object[] windows = Resources.FindObjectsOfTypeAll(CurveWindowType);
        for (int i = 0; i < windows.Length; i++)
        {
            if (windows[i] is EditorWindow win && win != null && IsOrphaned(win))
            {
                UnityEngine.Object.DestroyImmediate(win);
            }
        }
    }

    private static bool IsOrphaned(EditorWindow win)
    {
        if (ParentField == null) return false;
        UnityEngine.Object parent = ParentField.GetValue(win) as UnityEngine.Object;
        return parent == null;
    }
}
#endif
