#if UNITY_EDITOR
using UnityEditor;
using UnityEditorInternal;
using UnityEngine;

[CustomEditor(typeof(GlobalFogProfile)), CanEditMultipleObjects]
internal sealed class GlobalFogProfileEditor : Editor
{
    private void OnEnable() => Undo.undoRedoPerformed += RefreshSelection;
    private void OnDisable() => Undo.undoRedoPerformed -= RefreshSelection;

    public override void OnInspectorGUI()
    {
        if (DrawDefaultInspector()) RefreshSelection();
    }

    private void RefreshSelection()
    {
        foreach (var item in targets)
            if (item is GlobalFogProfile profile) Refresh(profile);
    }

    internal static void Refresh(GlobalFogProfile profile)
    {
        profile.NotifySettingsChanged();
        foreach (var fog in FindObjectsByType<GlobalVolumetricFog>(FindObjectsSortMode.None))
            if (fog.Profile == profile) fog.RefreshProfilePreview();
        EditorApplication.QueuePlayerLoopUpdate();
        InternalEditorUtility.RepaintAllViews();
    }
}
#endif
