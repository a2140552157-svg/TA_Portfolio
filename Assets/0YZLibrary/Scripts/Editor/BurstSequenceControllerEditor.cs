#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

internal sealed class Stage2BurstNoiseBuildProcessor : UnityEditor.Build.IProcessSceneWithReport
{
    public int callbackOrder => 0;
    public void OnProcessScene(UnityEngine.SceneManagement.Scene scene,UnityEditor.Build.Reporting.BuildReport report)
    {
        if (report == null) return;
        foreach (var root in scene.GetRootGameObjects())
            foreach (var controller in root.GetComponentsInChildren<BurstSequenceController>(true))
                controller.Stage2Rain.EnsureImpactBurstNoise();
    }
}

/// <summary>
/// 可视化多轨时间轴交互组件：同时服务于 Inspector 面板与独立宽屏 Dock 窗口。
/// 支持鼠标拖拽标尺、整体平移色块、拉动左右手柄调起止时间、实时曲线预览与 0.25x 慢放。
/// </summary>
internal sealed class BurstTimelineGUI
{
    private enum DragMode { None, Playhead, MoveClip, ResizeLeft, ResizeRight }
    private const int ImpactTrackIndex = -2;
    private const int BlackHoleTrackIndex = -3;
    private const int SpaceCollapseTrackIndex = -4;
    private const int CameraRecoilTrackIndex = -5;
    private const int MeteorEmergenceTrackIndex = -6;
    private const int GiantMeteorTrackIndex = -7;
    private const int CameraBumpySwayTrackIndex = -8;
    private const int YHSmokeTrackIndex = -9;
    private const int MeteorDescentPostTrackIndex = -10;
    private const int MeteorSwarmTrackIndex = -11;
    private const int CameraCutPullbackTrackIndex = -12;
    private const int GiantMeteorDescentPostTrackIndex = -13;
    private const int Stage2RainTrackIndex = -14;
    private const int Stage2ImpactTrackIndex = -15;
    private const int Stage3MeteorTrackIndex = -16;

    private DragMode dragMode = DragMode.None;
    private int draggingTrack = -1;
    private int selectedTrack = 0;
    private float dragStartMouseX;
    private float dragOrigStart;
    private float dragOrigEnd;
    private bool showRawInspector;

    private readonly Vector3[] curvePoints = new Vector3[24];

    private const float RowHeight = 28f;
    private const float RulerHeight = 22f;
    private const float HandleWidth = 7f;
    private const float PostDividerGap = 6f;

    public void Draw(BurstSequenceController ctrl, bool isStandaloneWindow, System.Action repaintCallback)
    {
        if (ctrl == null) return;
        if (ctrl.spaceCollapsePost == null) ctrl.spaceCollapsePost = new BurstSequenceController.SpaceCollapsePostTrack();
        if (ctrl.impactPost == null) ctrl.impactPost = new BurstSequenceController.ImpactPostTrack();
        if (ctrl.blackHolePost == null) ctrl.blackHolePost = new BurstSequenceController.BlackHolePostTrack();
        if (ctrl.cameraRecoil == null) ctrl.cameraRecoil = new BurstSequenceController.CameraRecoilTrack();
        if (ctrl.meteorEmergence == null) ctrl.meteorEmergence = new BurstSequenceController.MeteorEmergenceTrack();
        if (ctrl.yhSmokeTrack == null) ctrl.yhSmokeTrack = new BurstSequenceController.YHSmokeTrack();
        if (ctrl.meteorSwarm == null) ctrl.meteorSwarm = new BurstSequenceController.MeteorSwarmTrack();
        if (ctrl.giantMeteor == null) ctrl.giantMeteor = new BurstSequenceController.GiantMeteorTrack();
        if (ctrl.cameraBumpySway == null) ctrl.cameraBumpySway = new BurstSequenceController.CameraBumpySwayTrack();
        if (ctrl.meteorDescentPost == null) ctrl.meteorDescentPost = new BurstSequenceController.MeteorDescentPostTrack();
        if (ctrl.cameraCutPullback == null) ctrl.cameraCutPullback = new BurstSequenceController.CameraCutPullbackTrack();

        if (ctrl.tracks == null || ctrl.tracks.Count == 0)
        {
            EditorGUILayout.HelpBox("当前没有轨道，点击下方按钮生成默认 8 轨并自动绑定。", MessageType.Info);
            if (GUILayout.Button("生成星铁默认 8 轨并自动绑定", GUILayout.Height(28)))
            {
                Undo.RecordObject(ctrl, "Init Burst Tracks");
                ctrl.BuildDefaultTracks();
                ctrl.AutoBindChildren();
                ctrl.Evaluate(ctrl.currentTime);
                EditorUtility.SetDirty(ctrl);
                SceneView.RepaintAll();
            }
            return;
        }

        if (selectedTrack != ImpactTrackIndex
            && selectedTrack != BlackHoleTrackIndex
            && selectedTrack != SpaceCollapseTrackIndex
            && selectedTrack != CameraRecoilTrackIndex
            && selectedTrack != MeteorEmergenceTrackIndex
            && selectedTrack != YHSmokeTrackIndex
            && selectedTrack != GiantMeteorTrackIndex
            && selectedTrack != CameraBumpySwayTrackIndex
            && selectedTrack != MeteorDescentPostTrackIndex
            && selectedTrack != GiantMeteorDescentPostTrackIndex
            && selectedTrack != MeteorSwarmTrackIndex
            && selectedTrack != Stage2RainTrackIndex
            && selectedTrack != Stage2ImpactTrackIndex
            && selectedTrack != Stage3MeteorTrackIndex
            && selectedTrack != CameraCutPullbackTrackIndex)
        {
            selectedTrack = Mathf.Clamp(selectedTrack, 0, ctrl.tracks.Count - 1);
        }

        DrawTransportBar(ctrl, isStandaloneWindow, repaintCallback);
        EditorGUILayout.Space(4);
        DrawVisualTimeline(ctrl, isStandaloneWindow, repaintCallback);
        EditorGUILayout.Space(6);
        DrawSelectedTrackDetail(ctrl, repaintCallback);

        if (!isStandaloneWindow)
        {
            EditorGUILayout.Space(6);
            showRawInspector = EditorGUILayout.Foldout(showRawInspector, "展开原始字段列表（增删轨道 / 高级参数）", true);
        }
    }

    public bool ShowRawInspector => showRawInspector;

    private void DrawTransportBar(BurstSequenceController ctrl, bool isStandaloneWindow, System.Action repaint)
    {
        using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
        {
            // 第一行：播放 / 重播 / 速度档位
            using (new EditorGUILayout.HorizontalScope())
            {
                Color prevBg = GUI.backgroundColor;
                GUI.backgroundColor = ctrl.IsPlayingNow ? new Color(1f, 0.45f, 0.45f) : new Color(0.45f, 0.92f, 0.62f);
                if (GUILayout.Button(ctrl.IsPlayingNow ? "⏸ 暂停" : "▶ 播放", GUILayout.Height(26), GUILayout.MinWidth(68)))
                {
                    if (ctrl.IsPlayingNow) ctrl.Pause();
                    else ctrl.Play();
                    repaint?.Invoke();
                }
                GUI.backgroundColor = prevBg;

                if (GUILayout.Button("↺ 重播", GUILayout.Height(26), GUILayout.Width(58)))
                {
                    ctrl.Replay();
                    repaint?.Invoke();
                }

                GUILayout.Space(6);
                DrawCustomSpeedControl(ctrl, isStandaloneWindow);

                GUILayout.FlexibleSpace();
            }

            EditorGUILayout.Space(3);

            // 第二行：总时长 / 硬切点 / 循环 / 播完隐藏 / 当前秒数 / 自动绑定 / 重置节奏
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUIUtility.labelWidth = 44f;
                EditorGUI.BeginChangeCheck();
                float newTotal = EditorGUILayout.DelayedFloatField("总时长", ctrl.totalDuration, GUILayout.Width(84));
                bool totalChanged = EditorGUI.EndChangeCheck();

                EditorGUIUtility.labelWidth = 34f;
                EditorGUI.BeginChangeCheck();
                float newCut = EditorGUILayout.DelayedFloatField(new GUIContent("硬切", "阶段一硬切清场秒数(0=关)：早于此时间启动的前段轨道到此秒数瞬间隐藏且不变速，后续新轨无缝接棒"), ctrl.stageCutTime, GUILayout.Width(74));
                bool cutChanged = EditorGUI.EndChangeCheck();

                EditorGUIUtility.labelWidth = 30f;
                EditorGUI.BeginChangeCheck();
                bool newLoop;
                using (new EditorGUI.DisabledScope(ctrl.previewLoopRange))
                    newLoop = EditorGUILayout.Toggle("循环",ctrl.loop,GUILayout.Width(48));
                EditorGUIUtility.labelWidth = 52f;
                bool newHideComplete = EditorGUILayout.Toggle("播完隐藏", ctrl.hideOnComplete, GUILayout.Width(70));
                bool toggleChanged = EditorGUI.EndChangeCheck();
                EditorGUIUtility.labelWidth = 0f;

                if (totalChanged || cutChanged || toggleChanged)
                {
                    Undo.RecordObject(ctrl, "Edit Burst Playback");
                    if (totalChanged)
                    {
                        ctrl.totalDuration = Mathf.Max(0.2f, newTotal);
                        ctrl.currentTime = Mathf.Clamp(ctrl.currentTime, 0f, ctrl.totalDuration);
                    }
                    if (cutChanged)
                    {
                        // 不再按 totalDuration 强行裁剪 stageCutTime，避免修改总时长时误改用户已调好的硬切点
                        ctrl.stageCutTime = Mathf.Max(0f, newCut);
                    }
                    ctrl.loop = newLoop;
                    ctrl.hideOnComplete = newHideComplete;
                    ctrl.Evaluate(ctrl.currentTime);
                    EditorUtility.SetDirty(ctrl);
                    SceneView.RepaintAll();
                    EditorApplication.QueuePlayerLoopUpdate();
                }

                GUILayout.Label($"{ctrl.currentTime:0.00}s / {ctrl.totalDuration:0.00}s", EditorStyles.miniBoldLabel, GUILayout.Width(82));
                GUILayout.FlexibleSpace();

                if (GUILayout.Button("自动绑定", EditorStyles.miniButtonLeft, GUILayout.Width(60)))
                {
                    Undo.RecordObject(ctrl, "Auto Bind Burst Layers");
                    ctrl.AutoBindChildren();
                    ctrl.Evaluate(ctrl.currentTime);
                    EditorUtility.SetDirty(ctrl);
                    SceneView.RepaintAll();
                }
                if (GUILayout.Button("重置节奏", EditorStyles.miniButtonRight, GUILayout.Width(60)))
                {
                    Undo.RecordObject(ctrl, "Reset Burst Default Tracks");
                    ctrl.BuildDefaultTracks();
                    ctrl.AutoBindChildren();
                    ctrl.Evaluate(ctrl.currentTime);
                    EditorUtility.SetDirty(ctrl);
                    SceneView.RepaintAll();
                }
            }
            DrawPreviewRange(ctrl,repaint);
            if (!isStandaloneWindow && GUILayout.Button("独立宽屏窗口    Ctrl + Alt + Shift + B",GUILayout.Height(22)))
                BurstSequenceTimelineWindow.Open(ctrl);
        }
    }

    private static void DrawPreviewRange(BurstSequenceController ctrl,System.Action repaint)
    {
        Vector2 bounds = ctrl.PreviewBounds;
        float start = bounds.x, end = bounds.y;
        bool enabled, edited, secondShot;
        EditorGUILayout.Space(3);
        using (new EditorGUILayout.HorizontalScope())
        {
            enabled = EditorGUILayout.ToggleLeft("区间循环",ctrl.previewLoopRange,GUILayout.Width(78));
            EditorGUI.BeginChangeCheck();
            start = EditorGUILayout.DelayedFloatField(start,GUILayout.Width(48));
            start = Mathf.Clamp(start,0f,end - BurstSequenceController.MinPreviewSpan);
            EditorGUILayout.MinMaxSlider(ref start,ref end,0f,ctrl.totalDuration,GUILayout.MinWidth(50));
            end = EditorGUILayout.DelayedFloatField(end,GUILayout.Width(48));
            edited = EditorGUI.EndChangeCheck();
        }
        var cut = ctrl.cameraCutPullback;
        using (new EditorGUI.DisabledScope(cut == null || !cut.enabled || cut.startTime > ctrl.totalDuration - BurstSequenceController.MinPreviewSpan))
            secondShot = GUILayout.Button("循环第二镜",GUILayout.Height(22));
        if (edited)
        {
            enabled = true;
            start = Mathf.Clamp(Mathf.Round(start * 100f) * 0.01f,0f,ctrl.totalDuration - BurstSequenceController.MinPreviewSpan);
            end = Mathf.Clamp(Mathf.Round(end * 100f) * 0.01f,start + BurstSequenceController.MinPreviewSpan,ctrl.totalDuration);
        }
        if (secondShot)
        {
            enabled = true;
            start = Mathf.Max(0f,cut.startTime);
            end = ctrl.totalDuration;
        }
        if (!edited && !secondShot && enabled == ctrl.previewLoopRange) return;
        Undo.RecordObject(ctrl,"调整预览循环区间");
        ctrl.previewLoopRange = enabled;
        ctrl.previewRange = new Vector2(start,end);
        if (secondShot) ctrl.Replay();
        else if (enabled && (ctrl.currentTime < start || ctrl.currentTime >= end || !ctrl.IsPlayingNow))
        {
            ctrl.previewInEditMode = true;
            ctrl.currentTime = start;
            ctrl.Evaluate(start);
        }
        EditorUtility.SetDirty(ctrl);
        SceneView.RepaintAll();
        EditorApplication.QueuePlayerLoopUpdate();
        repaint?.Invoke();
    }

    private static void DrawCustomSpeedControl(BurstSequenceController ctrl, bool isStandaloneWindow)
    {
        using (new EditorGUILayout.VerticalScope(GUILayout.Height(26)))
        {
            GUILayout.FlexibleSpace();
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUI.BeginChangeCheck();
                GUILayout.Label("倍速", EditorStyles.miniLabel, GUILayout.Width(28));
                float sliderW = isStandaloneWindow ? 110f : 68f;
                float newSpeed = GUILayout.HorizontalSlider(Mathf.Clamp(ctrl.playbackSpeed, 0.05f, 3.0f), 0.05f, 3.0f, GUILayout.Width(sliderW));
                if (EditorGUI.EndChangeCheck())
                {
                    Undo.RecordObject(ctrl, "Set Burst Speed");
                    ctrl.playbackSpeed = Mathf.Round(newSpeed * 100f) * 0.01f;
                    EditorUtility.SetDirty(ctrl);
                }

                EditorGUI.BeginChangeCheck();
                float typedSpeed = EditorGUILayout.DelayedFloatField(ctrl.playbackSpeed, GUILayout.Width(42));
                if (EditorGUI.EndChangeCheck())
                {
                    Undo.RecordObject(ctrl, "Set Burst Speed");
                    ctrl.playbackSpeed = Mathf.Clamp(typedSpeed, 0.01f, 10f);
                    EditorUtility.SetDirty(ctrl);
                }

                GUILayout.Label("x", EditorStyles.miniLabel, GUILayout.Width(10));

                bool isDefault = Mathf.Approximately(ctrl.playbackSpeed, 1f);
                using (new EditorGUI.DisabledScope(isDefault))
                {
                    if (GUILayout.Button("1x", EditorStyles.miniButton, GUILayout.Width(26)))
                    {
                        Undo.RecordObject(ctrl, "Reset Burst Speed");
                        ctrl.playbackSpeed = 1f;
                        EditorUtility.SetDirty(ctrl);
                    }
                }
            }
            GUILayout.FlexibleSpace();
        }
    }

    private void DrawVisualTimeline(BurstSequenceController ctrl, bool isStandaloneWindow, System.Action repaint)
    {
        int count = ctrl.tracks.Count;
        float totalH = RulerHeight + (count + 15) * RowHeight + PostDividerGap + 4f;
        Rect outerRect = GUILayoutUtility.GetRect(100f, totalH, GUILayout.ExpandWidth(true));

        float labelColW = isStandaloneWindow ? 190f : Mathf.Clamp(outerRect.width * 0.34f, 112f, 165f);
        Rect timelineArea = new Rect(outerRect.x + labelColW, outerRect.y, Mathf.Max(outerRect.width - labelColW, 60f), outerRect.height);
        Rect rulerRect = new Rect(timelineArea.x, outerRect.y, timelineArea.width, RulerHeight);

        Event e = Event.current;
        float totalDur = Mathf.Max(ctrl.totalDuration, 0.2f);
        float pxPerSec = timelineArea.width / totalDur;

        // 1. 背景与边框
        if (e.type == EventType.Repaint)
        {
            EditorGUI.DrawRect(outerRect, new Color(0.14f, 0.14f, 0.16f));
            EditorGUI.DrawRect(new Rect(outerRect.x, outerRect.y, labelColW, RulerHeight), new Color(0.18f, 0.18f, 0.21f));
            EditorGUI.DrawRect(rulerRect, new Color(0.19f, 0.20f, 0.23f));

            GUI.Label(new Rect(outerRect.x + 6f, outerRect.y + 3f, labelColW - 8f, RulerHeight - 4f),
                "轨道（拖色块/边缘调时间）", EditorStyles.miniLabel);

            DrawTimeRulerTicks(rulerRect, timelineArea, totalDur, pxPerSec);
        }

        // 2. 逐行绘制轨道头与可拖拽色块
        for (int i = 0; i < count; i++)
        {
            var track = ctrl.tracks[i];
            float y = outerRect.y + RulerHeight + i * RowHeight;
            Rect rowRect = new Rect(outerRect.x, y, outerRect.width, RowHeight);
            Rect headerRect = new Rect(outerRect.x, y, labelColW, RowHeight);
            Rect laneRect = new Rect(timelineArea.x, y, timelineArea.width, RowHeight);

            bool isSelected = (i == selectedTrack);

            if (e.type == EventType.Repaint)
            {
                Color rowBg = isSelected
                    ? new Color(0.24f, 0.27f, 0.34f)
                    : ((i % 2 == 0) ? new Color(0.16f, 0.16f, 0.18f) : new Color(0.135f, 0.135f, 0.155f));
                EditorGUI.DrawRect(rowRect, rowBg);
                EditorGUI.DrawRect(new Rect(outerRect.x, y + RowHeight - 1f, outerRect.width, 1f), new Color(0.10f, 0.10f, 0.12f));
            }

            // 左侧：开关 + 独奏(S) + 短名称（点击选中该轨）
            Rect toggleRect = new Rect(headerRect.x + 4f, y + 6f, 16f, 16f);
            bool newEnabled = GUI.Toggle(toggleRect, track.enabled, GUIContent.none);
            if (newEnabled != track.enabled)
            {
                Undo.RecordObject(ctrl, "Toggle Burst Track");
                track.enabled = newEnabled;
                ctrl.Evaluate(ctrl.currentTime);
                EditorUtility.SetDirty(ctrl);
                SceneView.RepaintAll();
            }

            Rect soloRect = new Rect(headerRect.x + 22f, y + 5f, 18f, 18f);
            bool isSolo = IsTrackSolo(ctrl, i);
            Color prevBg = GUI.backgroundColor;
            if (isSolo) GUI.backgroundColor = new Color(1f, 0.80f, 0.25f);
            if (GUI.Button(soloRect, "S", EditorStyles.miniButton))
            {
                Undo.RecordObject(ctrl, "Solo Burst Track");
                ToggleSolo(ctrl, i, isSolo);
                ctrl.Evaluate(ctrl.currentTime);
                EditorUtility.SetDirty(ctrl);
                SceneView.RepaintAll();
            }
            GUI.backgroundColor = prevBg;

            // 状态小圆点（绿=已绑定，红=未绑定）
            Color dotCol = track.targetRenderer != null ? GetTrackColor(track.kind) : new Color(0.85f, 0.25f, 0.25f);
            if (e.type == EventType.Repaint)
            {
                EditorGUI.DrawRect(new Rect(headerRect.x + 44f, y + 10f, 6f, 8f), dotCol);
            }

            Rect nameRect = new Rect(headerRect.x + 54f, y + 2f, labelColW - 58f, RowHeight - 4f);
            if (GUI.Button(nameRect, GetShortTrackName(track), isSelected ? EditorStyles.boldLabel : EditorStyles.miniLabel))
            {
                selectedTrack = i;
                repaint?.Invoke();
            }

            // 右侧时间条色块
            float x0 = laneRect.x + Mathf.Clamp(track.startTime, 0f, totalDur) * pxPerSec;
            float x1 = laneRect.x + Mathf.Clamp(track.endTime, 0f, totalDur) * pxPerSec;
            float clipW = Mathf.Max(x1 - x0, 8f);
            Rect clipRect = new Rect(x0, y + 3f, clipW, RowHeight - 6f);
            Rect leftHandle = new Rect(x0 - 3f, clipRect.y, HandleWidth + 3f, clipRect.height);
            Rect rightHandle = new Rect(x0 + clipW - HandleWidth, clipRect.y, HandleWidth + 3f, clipRect.height);

            EditorGUIUtility.AddCursorRect(leftHandle, MouseCursor.ResizeHorizontal);
            EditorGUIUtility.AddCursorRect(rightHandle, MouseCursor.ResizeHorizontal);
            EditorGUIUtility.AddCursorRect(new Rect(x0 + HandleWidth, clipRect.y, Mathf.Max(clipW - HandleWidth * 2f, 0f), clipRect.height), MouseCursor.MoveArrow);

            if (e.type == EventType.Repaint)
            {
                Color baseCol = GetTrackColor(track.kind);
                float alphaMul = track.enabled ? (isSelected ? 0.92f : 0.72f) : 0.24f;
                Color fillCol = new Color(baseCol.r * 0.58f, baseCol.g * 0.58f, baseCol.b * 0.58f, alphaMul);
                Color borderCol = isSelected ? Color.white : new Color(baseCol.r, baseCol.g, baseCol.b, alphaMul);

                EditorGUI.DrawRect(clipRect, fillCol);

                // 色块内绘制半透明白色曲线缩略图，一眼看清峰值与衰减
                DrawMiniCurve(clipRect, track.valueCurve, new Color(1f, 1f, 1f, track.enabled ? 0.58f : 0.18f));

                // 若启用了阶段一硬切，把被切掉的尾段压暗提示（原速度不变，到硬切点即瞬隐）
                if (ctrl.stageCutTime > 0.001f && track.startTime < ctrl.stageCutTime - 0.0001f && track.endTime > ctrl.stageCutTime)
                {
                    float cutX = laneRect.x + Mathf.Clamp(ctrl.stageCutTime, 0f, totalDur) * pxPerSec;
                    if (cutX < clipRect.xMax)
                    {
                        EditorGUI.DrawRect(new Rect(Mathf.Max(cutX, clipRect.x), clipRect.y, clipRect.xMax - Mathf.Max(cutX, clipRect.x), clipRect.height), new Color(0.06f, 0.06f, 0.08f, 0.72f));
                    }
                }

                // 左右拖拽高亮手柄条
                EditorGUI.DrawRect(new Rect(clipRect.x, clipRect.y, 3f, clipRect.height), borderCol);
                EditorGUI.DrawRect(new Rect(clipRect.xMax - 3f, clipRect.y, 3f, clipRect.height), borderCol);
                EditorGUI.DrawRect(new Rect(clipRect.x, clipRect.y, clipRect.width, 1.5f), borderCol);
                EditorGUI.DrawRect(new Rect(clipRect.x, clipRect.yMax - 1.5f, clipRect.width, 1.5f), borderCol);

                // 时间文字标签
                if (clipRect.width > 56f)
                {
                    string timeLabel = $"{track.startTime:0.00} - {track.endTime:0.00}s";
                    var style = new GUIStyle(EditorStyles.miniBoldLabel)
                    {
                        alignment = TextAnchor.MiddleCenter,
                        normal = { textColor = track.enabled ? Color.white : new Color(1f, 1f, 1f, 0.45f) }
                    };
                    GUI.Label(clipRect, timeLabel, style);
                }
            }

            // 鼠标按下命中检测
            if (e.type == EventType.MouseDown && e.button == 0 && laneRect.Contains(e.mousePosition))
            {
                selectedTrack = i;
                if (leftHandle.Contains(e.mousePosition))
                {
                    BeginClipDrag(ctrl, i, DragMode.ResizeLeft, e.mousePosition.x);
                }
                else if (rightHandle.Contains(e.mousePosition))
                {
                    BeginClipDrag(ctrl, i, DragMode.ResizeRight, e.mousePosition.x);
                }
                else if (clipRect.Contains(e.mousePosition))
                {
                    BeginClipDrag(ctrl, i, DragMode.MoveClip, e.mousePosition.x);
                }
                else
                {
                    dragMode = DragMode.Playhead;
                    ScrubPlayhead(ctrl, e.mousePosition.x, timelineArea, totalDur);
                }
                e.Use();
                repaint?.Invoke();
            }
        }

        // 2.4 爆发前空间坍缩扭曲后处理轨道（★ 空间坍缩扭曲：引力向心拉伸 + 时空旋涡 + 向心引力波纹）
        {
            var sc = ctrl.spaceCollapsePost;
            float divY = outerRect.y + RulerHeight + count * RowHeight;
            float scY = divY + PostDividerGap;
            Rect rowRect = new Rect(outerRect.x, scY, outerRect.width, RowHeight);
            Rect headerRect = new Rect(outerRect.x, scY, labelColW, RowHeight);
            Rect laneRect = new Rect(timelineArea.x, scY, timelineArea.width, RowHeight);
            bool isSelected = (selectedTrack == SpaceCollapseTrackIndex);

            if (e.type == EventType.Repaint)
            {
                EditorGUI.DrawRect(new Rect(outerRect.x, divY + 2f, outerRect.width, 2f), new Color(0.95f, 0.78f, 0.30f, 0.45f));
                Color rowBg = isSelected ? new Color(0.18f, 0.28f, 0.36f) : new Color(0.14f, 0.17f, 0.21f);
                EditorGUI.DrawRect(rowRect, rowBg);
                EditorGUI.DrawRect(new Rect(outerRect.x, scY + RowHeight - 1f, outerRect.width, 1f), new Color(0.10f, 0.10f, 0.12f));
            }

            Rect toggleRect = new Rect(headerRect.x + 4f, scY + 6f, 16f, 16f);
            bool newScEnabled = GUI.Toggle(toggleRect, sc.enabled, GUIContent.none);
            if (newScEnabled != sc.enabled)
            {
                Undo.RecordObject(ctrl, "Toggle Space Collapse Post Track");
                sc.enabled = newScEnabled;
                ctrl.Evaluate(ctrl.currentTime);
                EditorUtility.SetDirty(ctrl);
                SceneView.RepaintAll();
            }

            if (e.type == EventType.Repaint)
            {
                EditorGUI.DrawRect(new Rect(headerRect.x + 25f, scY + 10f, 6f, 8f), new Color(0.42f, 0.78f, 1.0f));
            }

            Rect nameRect = new Rect(headerRect.x + 36f, scY + 2f, labelColW - 40f, RowHeight - 4f);
            if (GUI.Button(nameRect, "★ 空间坍缩扭曲", isSelected ? EditorStyles.boldLabel : EditorStyles.miniLabel))
            {
                selectedTrack = SpaceCollapseTrackIndex;
                repaint?.Invoke();
            }

            float x0 = laneRect.x + Mathf.Clamp(sc.startTime, 0f, totalDur) * pxPerSec;
            float x1 = laneRect.x + Mathf.Clamp(sc.endTime, 0f, totalDur) * pxPerSec;
            float clipW = Mathf.Max(x1 - x0, 8f);
            Rect clipRect = new Rect(x0, scY + 3f, clipW, RowHeight - 6f);
            Rect leftHandle = new Rect(x0 - 3f, clipRect.y, HandleWidth + 3f, clipRect.height);
            Rect rightHandle = new Rect(x0 + clipW - HandleWidth, clipRect.y, HandleWidth + 3f, clipRect.height);

            EditorGUIUtility.AddCursorRect(leftHandle, MouseCursor.ResizeHorizontal);
            EditorGUIUtility.AddCursorRect(rightHandle, MouseCursor.ResizeHorizontal);
            EditorGUIUtility.AddCursorRect(new Rect(x0 + HandleWidth, clipRect.y, Mathf.Max(clipW - HandleWidth * 2f, 0f), clipRect.height), MouseCursor.MoveArrow);

            if (e.type == EventType.Repaint)
            {
                float alphaMul = sc.enabled ? (isSelected ? 0.94f : 0.78f) : 0.24f;
                Color fillCol = new Color(0.20f, 0.38f, 0.56f, alphaMul);
                Color borderCol = isSelected ? Color.white : new Color(0.48f, 0.85f, 1.0f, alphaMul);

                EditorGUI.DrawRect(clipRect, fillCol);
                DrawMiniCurve(clipRect, sc.intensityCurve, new Color(0.75f, 0.96f, 1f, sc.enabled ? 0.85f : 0.22f));

                EditorGUI.DrawRect(new Rect(clipRect.x, clipRect.y, 3f, clipRect.height), borderCol);
                EditorGUI.DrawRect(new Rect(clipRect.xMax - 3f, clipRect.y, 3f, clipRect.height), borderCol);
                EditorGUI.DrawRect(new Rect(clipRect.x, clipRect.y, clipRect.width, 1.5f), borderCol);
                EditorGUI.DrawRect(new Rect(clipRect.x, clipRect.yMax - 1.5f, clipRect.width, 1.5f), borderCol);

                if (clipRect.width > 56f)
                {
                    string timeLabel = $"{sc.startTime:0.00} - {sc.endTime:0.00}s";
                    var style = new GUIStyle(EditorStyles.miniBoldLabel)
                    {
                        alignment = TextAnchor.MiddleCenter,
                        normal = { textColor = sc.enabled ? Color.white : new Color(1f, 1f, 1f, 0.45f) }
                    };
                    GUI.Label(clipRect, timeLabel, style);
                }
            }

            if (e.type == EventType.MouseDown && e.button == 0 && laneRect.Contains(e.mousePosition))
            {
                selectedTrack = SpaceCollapseTrackIndex;
                if (leftHandle.Contains(e.mousePosition)) BeginClipDrag(ctrl, SpaceCollapseTrackIndex, DragMode.ResizeLeft, e.mousePosition.x);
                else if (rightHandle.Contains(e.mousePosition)) BeginClipDrag(ctrl, SpaceCollapseTrackIndex, DragMode.ResizeRight, e.mousePosition.x);
                else if (clipRect.Contains(e.mousePosition)) BeginClipDrag(ctrl, SpaceCollapseTrackIndex, DragMode.MoveClip, e.mousePosition.x);
                else
                {
                    dragMode = DragMode.Playhead;
                    ScrubPlayhead(ctrl, e.mousePosition.x, timelineArea, totalDur);
                }
                e.Use();
                repaint?.Invoke();
            }
        }

        // 2.5 独立屏幕后处理轨道（★ 冲击帧后处理：黑白高反差 + Directional Scratch 径向拉丝）
        {
            var post = ctrl.impactPost;
            float postY = outerRect.y + RulerHeight + (count + 1) * RowHeight + PostDividerGap;
            Rect rowRect = new Rect(outerRect.x, postY, outerRect.width, RowHeight);
            Rect headerRect = new Rect(outerRect.x, postY, labelColW, RowHeight);
            Rect laneRect = new Rect(timelineArea.x, postY, timelineArea.width, RowHeight);
            bool isSelected = (selectedTrack == ImpactTrackIndex);

            if (e.type == EventType.Repaint)
            {
                Color rowBg = isSelected ? new Color(0.30f, 0.27f, 0.20f) : new Color(0.18f, 0.17f, 0.15f);
                EditorGUI.DrawRect(rowRect, rowBg);
                EditorGUI.DrawRect(new Rect(outerRect.x, postY + RowHeight - 1f, outerRect.width, 1f), new Color(0.10f, 0.10f, 0.12f));
            }

            Rect toggleRect = new Rect(headerRect.x + 4f, postY + 6f, 16f, 16f);
            bool newPostEnabled = GUI.Toggle(toggleRect, post.enabled, GUIContent.none);
            if (newPostEnabled != post.enabled)
            {
                Undo.RecordObject(ctrl, "Toggle Impact Post Track");
                post.enabled = newPostEnabled;
                ctrl.Evaluate(ctrl.currentTime);
                EditorUtility.SetDirty(ctrl);
                SceneView.RepaintAll();
            }

            if (e.type == EventType.Repaint)
            {
                EditorGUI.DrawRect(new Rect(headerRect.x + 25f, postY + 10f, 6f, 8f), new Color(1.0f, 0.85f, 0.35f));
            }

            Rect nameRect = new Rect(headerRect.x + 36f, postY + 2f, labelColW - 40f, RowHeight - 4f);
            if (GUI.Button(nameRect, "★ 冲击帧后处理", isSelected ? EditorStyles.boldLabel : EditorStyles.miniLabel))
            {
                selectedTrack = ImpactTrackIndex;
                repaint?.Invoke();
            }

            float x0 = laneRect.x + Mathf.Clamp(post.startTime, 0f, totalDur) * pxPerSec;
            float x1 = laneRect.x + Mathf.Clamp(post.endTime, 0f, totalDur) * pxPerSec;
            float clipW = Mathf.Max(x1 - x0, 8f);
            Rect clipRect = new Rect(x0, postY + 3f, clipW, RowHeight - 6f);
            Rect leftHandle = new Rect(x0 - 3f, clipRect.y, HandleWidth + 3f, clipRect.height);
            Rect rightHandle = new Rect(x0 + clipW - HandleWidth, clipRect.y, HandleWidth + 3f, clipRect.height);

            EditorGUIUtility.AddCursorRect(leftHandle, MouseCursor.ResizeHorizontal);
            EditorGUIUtility.AddCursorRect(rightHandle, MouseCursor.ResizeHorizontal);
            EditorGUIUtility.AddCursorRect(new Rect(x0 + HandleWidth, clipRect.y, Mathf.Max(clipW - HandleWidth * 2f, 0f), clipRect.height), MouseCursor.MoveArrow);

            if (e.type == EventType.Repaint)
            {
                float alphaMul = post.enabled ? (isSelected ? 0.94f : 0.78f) : 0.24f;
                Color fillCol = new Color(0.56f, 0.46f, 0.18f, alphaMul);
                Color borderCol = isSelected ? Color.white : new Color(1.0f, 0.85f, 0.38f, alphaMul);

                EditorGUI.DrawRect(clipRect, fillCol);
                // 白色=黑白冲击总强度曲线，青色=Directional Scratch 锯齿拉丝扭曲曲线
                DrawMiniCurve(clipRect, post.intensityCurve, new Color(1f, 1f, 1f, post.enabled ? 0.75f : 0.22f));
                DrawMiniCurve(clipRect, post.warpCurve, new Color(0.35f, 0.95f, 1f, post.enabled ? 0.75f : 0.22f));

                EditorGUI.DrawRect(new Rect(clipRect.x, clipRect.y, 3f, clipRect.height), borderCol);
                EditorGUI.DrawRect(new Rect(clipRect.xMax - 3f, clipRect.y, 3f, clipRect.height), borderCol);
                EditorGUI.DrawRect(new Rect(clipRect.x, clipRect.y, clipRect.width, 1.5f), borderCol);
                EditorGUI.DrawRect(new Rect(clipRect.x, clipRect.yMax - 1.5f, clipRect.width, 1.5f), borderCol);

                if (clipRect.width > 56f)
                {
                    string timeLabel = $"{post.startTime:0.00} - {post.endTime:0.00}s";
                    var style = new GUIStyle(EditorStyles.miniBoldLabel)
                    {
                        alignment = TextAnchor.MiddleCenter,
                        normal = { textColor = post.enabled ? Color.white : new Color(1f, 1f, 1f, 0.45f) }
                    };
                    GUI.Label(clipRect, timeLabel, style);
                }
            }

            if (e.type == EventType.MouseDown && e.button == 0 && laneRect.Contains(e.mousePosition))
            {
                selectedTrack = ImpactTrackIndex;
                if (leftHandle.Contains(e.mousePosition)) BeginClipDrag(ctrl, ImpactTrackIndex, DragMode.ResizeLeft, e.mousePosition.x);
                else if (rightHandle.Contains(e.mousePosition)) BeginClipDrag(ctrl, ImpactTrackIndex, DragMode.ResizeRight, e.mousePosition.x);
                else if (clipRect.Contains(e.mousePosition)) BeginClipDrag(ctrl, ImpactTrackIndex, DragMode.MoveClip, e.mousePosition.x);
                else
                {
                    dragMode = DragMode.Playhead;
                    ScrubPlayhead(ctrl, e.mousePosition.x, timelineArea, totalDur);
                }
                e.Use();
                repaint?.Invoke();
            }
        }

        // 2c. 专属第二段黑洞爆发镜头后处理轨道（径向模糊/色散 + 动态暗角/暖金曝光 + 高频微震/广角脉冲）
        {
            var bh = ctrl.blackHolePost;
            float bhY = outerRect.y + RulerHeight + (count + 2) * RowHeight + PostDividerGap;
            Rect rowRect = new Rect(outerRect.x, bhY, outerRect.width, RowHeight);
            Rect headerRect = new Rect(outerRect.x, bhY, labelColW, RowHeight);
            Rect laneRect = new Rect(timelineArea.x, bhY, timelineArea.width, RowHeight);
            bool isSelected = (selectedTrack == BlackHoleTrackIndex);

            if (e.type == EventType.Repaint)
            {
                Color rowBg = isSelected ? new Color(0.28f, 0.22f, 0.34f) : new Color(0.17f, 0.15f, 0.20f);
                EditorGUI.DrawRect(rowRect, rowBg);
                EditorGUI.DrawRect(new Rect(outerRect.x, bhY + RowHeight - 1f, outerRect.width, 1f), new Color(0.10f, 0.10f, 0.12f));
            }

            Rect toggleRect = new Rect(headerRect.x + 4f, bhY + 6f, 16f, 16f);
            bool newBhEnabled = GUI.Toggle(toggleRect, bh.enabled, GUIContent.none);
            if (newBhEnabled != bh.enabled)
            {
                Undo.RecordObject(ctrl, "Toggle Black Hole Post Track");
                bh.enabled = newBhEnabled;
                ctrl.Evaluate(ctrl.currentTime);
                EditorUtility.SetDirty(ctrl);
                SceneView.RepaintAll();
            }

            if (e.type == EventType.Repaint)
            {
                EditorGUI.DrawRect(new Rect(headerRect.x + 25f, bhY + 10f, 6f, 8f), new Color(0.95f, 0.58f, 0.25f));
            }

            Rect nameRect = new Rect(headerRect.x + 36f, bhY + 2f, labelColW - 40f, RowHeight - 4f);
            if (GUI.Button(nameRect, "★ 黑洞镜头冲击", isSelected ? EditorStyles.boldLabel : EditorStyles.miniLabel))
            {
                selectedTrack = BlackHoleTrackIndex;
                repaint?.Invoke();
            }

            float x0 = laneRect.x + Mathf.Clamp(bh.startTime, 0f, totalDur) * pxPerSec;
            float x1 = laneRect.x + Mathf.Clamp(bh.endTime, 0f, totalDur) * pxPerSec;
            float clipW = Mathf.Max(x1 - x0, 8f);
            Rect clipRect = new Rect(x0, bhY + 3f, clipW, RowHeight - 6f);
            Rect leftHandle = new Rect(x0 - 3f, clipRect.y, HandleWidth + 3f, clipRect.height);
            Rect rightHandle = new Rect(x0 + clipW - HandleWidth, clipRect.y, HandleWidth + 3f, clipRect.height);

            EditorGUIUtility.AddCursorRect(leftHandle, MouseCursor.ResizeHorizontal);
            EditorGUIUtility.AddCursorRect(rightHandle, MouseCursor.ResizeHorizontal);
            EditorGUIUtility.AddCursorRect(new Rect(x0 + HandleWidth, clipRect.y, Mathf.Max(clipW - HandleWidth * 2f, 0f), clipRect.height), MouseCursor.MoveArrow);

            if (e.type == EventType.Repaint)
            {
                float alphaMul = bh.enabled ? (isSelected ? 0.94f : 0.78f) : 0.24f;
                Color fillCol = new Color(0.42f, 0.24f, 0.56f, alphaMul);
                Color borderCol = isSelected ? Color.white : new Color(0.98f, 0.68f, 0.28f, alphaMul);

                EditorGUI.DrawRect(clipRect, fillCol);
                // 白色=总体冲击强度(模糊/色散/暗角/微震/广角)，琥珀金=曝光与暖金漫射曲线
                DrawMiniCurve(clipRect, bh.intensityCurve, new Color(1f, 1f, 1f, bh.enabled ? 0.78f : 0.22f));
                DrawMiniCurve(clipRect, bh.warmSurgeCurve, new Color(1f, 0.76f, 0.28f, bh.enabled ? 0.85f : 0.22f));

                EditorGUI.DrawRect(new Rect(clipRect.x, clipRect.y, 3f, clipRect.height), borderCol);
                EditorGUI.DrawRect(new Rect(clipRect.xMax - 3f, clipRect.y, 3f, clipRect.height), borderCol);
                EditorGUI.DrawRect(new Rect(clipRect.x, clipRect.y, clipRect.width, 1.5f), borderCol);
                EditorGUI.DrawRect(new Rect(clipRect.x, clipRect.yMax - 1.5f, clipRect.width, 1.5f), borderCol);

                if (clipRect.width > 56f)
                {
                    string timeLabel = $"{bh.startTime:0.00} - {bh.endTime:0.00}s";
                    var style = new GUIStyle(EditorStyles.miniBoldLabel)
                    {
                        alignment = TextAnchor.MiddleCenter,
                        normal = { textColor = bh.enabled ? Color.white : new Color(1f, 1f, 1f, 0.45f) }
                    };
                    GUI.Label(clipRect, timeLabel, style);
                }
            }

            if (e.type == EventType.MouseDown && e.button == 0 && laneRect.Contains(e.mousePosition))
            {
                selectedTrack = BlackHoleTrackIndex;
                if (leftHandle.Contains(e.mousePosition)) BeginClipDrag(ctrl, BlackHoleTrackIndex, DragMode.ResizeLeft, e.mousePosition.x);
                else if (rightHandle.Contains(e.mousePosition)) BeginClipDrag(ctrl, BlackHoleTrackIndex, DragMode.ResizeRight, e.mousePosition.x);
                else if (clipRect.Contains(e.mousePosition)) BeginClipDrag(ctrl, BlackHoleTrackIndex, DragMode.MoveClip, e.mousePosition.x);
                else
                {
                    dragMode = DragMode.Playhead;
                    ScrubPlayhead(ctrl, e.mousePosition.x, timelineArea, totalDur);
                }
                e.Use();
                repaint?.Invoke();
            }
        }

        // 2d. 爆炸后 3D 相机震退冲击轨道（★ 相机震退冲击：纯 3D 物理后退 + 广角张开）
        {
            var cr = ctrl.cameraRecoil;
            float camY = outerRect.y + RulerHeight + (count + 3) * RowHeight + PostDividerGap;
            Rect rowRect = new Rect(outerRect.x, camY, outerRect.width, RowHeight);
            Rect headerRect = new Rect(outerRect.x, camY, labelColW, RowHeight);
            Rect laneRect = new Rect(timelineArea.x, camY, timelineArea.width, RowHeight);
            bool isSelected = (selectedTrack == CameraRecoilTrackIndex);

            if (e.type == EventType.Repaint)
            {
                Color rowBg = isSelected ? new Color(0.16f, 0.30f, 0.28f) : new Color(0.13f, 0.18f, 0.17f);
                EditorGUI.DrawRect(rowRect, rowBg);
                EditorGUI.DrawRect(new Rect(outerRect.x, camY + RowHeight - 1f, outerRect.width, 1f), new Color(0.10f, 0.10f, 0.12f));
            }

            Rect toggleRect = new Rect(headerRect.x + 4f, camY + 6f, 16f, 16f);
            bool newCrEnabled = GUI.Toggle(toggleRect, cr.enabled, GUIContent.none);
            if (newCrEnabled != cr.enabled)
            {
                Undo.RecordObject(ctrl, "Toggle Camera Recoil Track");
                cr.enabled = newCrEnabled;
                ctrl.Evaluate(ctrl.currentTime);
                EditorUtility.SetDirty(ctrl);
                SceneView.RepaintAll();
                EditorApplication.QueuePlayerLoopUpdate();
            }

            if (e.type == EventType.Repaint)
            {
                EditorGUI.DrawRect(new Rect(headerRect.x + 25f, camY + 10f, 6f, 8f), new Color(0.24f, 0.88f, 0.68f));
            }

            Rect nameRect = new Rect(headerRect.x + 36f, camY + 2f, labelColW - 40f, RowHeight - 4f);
            if (GUI.Button(nameRect, "★ 相机震退冲击", isSelected ? EditorStyles.boldLabel : EditorStyles.miniLabel))
            {
                selectedTrack = CameraRecoilTrackIndex;
                repaint?.Invoke();
            }

            float x0 = laneRect.x + Mathf.Clamp(cr.startTime, 0f, totalDur) * pxPerSec;
            float x1 = laneRect.x + Mathf.Clamp(cr.endTime, 0f, totalDur) * pxPerSec;
            float clipW = Mathf.Max(x1 - x0, 8f);
            Rect clipRect = new Rect(x0, camY + 3f, clipW, RowHeight - 6f);
            Rect leftHandle = new Rect(x0 - 3f, clipRect.y, HandleWidth + 3f, clipRect.height);
            Rect rightHandle = new Rect(x0 + clipW - HandleWidth, clipRect.y, HandleWidth + 3f, clipRect.height);

            EditorGUIUtility.AddCursorRect(leftHandle, MouseCursor.ResizeHorizontal);
            EditorGUIUtility.AddCursorRect(rightHandle, MouseCursor.ResizeHorizontal);
            EditorGUIUtility.AddCursorRect(new Rect(x0 + HandleWidth, clipRect.y, Mathf.Max(clipW - HandleWidth * 2f, 0f), clipRect.height), MouseCursor.MoveArrow);

            if (e.type == EventType.Repaint)
            {
                float alphaMul = cr.enabled ? (isSelected ? 0.94f : 0.78f) : 0.24f;
                Color fillCol = new Color(0.14f, 0.44f, 0.36f, alphaMul);
                Color borderCol = isSelected ? Color.white : new Color(0.30f, 0.95f, 0.74f, alphaMul);

                EditorGUI.DrawRect(clipRect, fillCol);
                DrawMiniCurve(clipRect, cr.recoilCurve, new Color(0.74f, 1.0f, 0.90f, cr.enabled ? 0.88f : 0.22f));

                // 若开启“保持退后位”，在右侧尾部画一条半透明青绿延续指示带
                if (cr.holdAtEnd && cr.enabled && clipRect.xMax < laneRect.xMax)
                {
                    EditorGUI.DrawRect(
                        new Rect(clipRect.xMax, clipRect.y + 4f, laneRect.xMax - clipRect.xMax, clipRect.height - 8f),
                        new Color(0.24f, 0.88f, 0.68f, 0.22f)
                    );
                }

                EditorGUI.DrawRect(new Rect(clipRect.x, clipRect.y, 3f, clipRect.height), borderCol);
                EditorGUI.DrawRect(new Rect(clipRect.xMax - 3f, clipRect.y, 3f, clipRect.height), borderCol);
                EditorGUI.DrawRect(new Rect(clipRect.x, clipRect.y, clipRect.width, 1.5f), borderCol);
                EditorGUI.DrawRect(new Rect(clipRect.x, clipRect.yMax - 1.5f, clipRect.width, 1.5f), borderCol);

                if (clipRect.width > 56f)
                {
                    string timeLabel = $"{cr.startTime:0.00} - {cr.endTime:0.00}s";
                    var style = new GUIStyle(EditorStyles.miniBoldLabel)
                    {
                        alignment = TextAnchor.MiddleCenter,
                        normal = { textColor = cr.enabled ? Color.white : new Color(1f, 1f, 1f, 0.45f) }
                    };
                    GUI.Label(clipRect, timeLabel, style);
                }
            }

            if (e.type == EventType.MouseDown && e.button == 0 && laneRect.Contains(e.mousePosition))
            {
                selectedTrack = CameraRecoilTrackIndex;
                if (leftHandle.Contains(e.mousePosition)) BeginClipDrag(ctrl, CameraRecoilTrackIndex, DragMode.ResizeLeft, e.mousePosition.x);
                else if (rightHandle.Contains(e.mousePosition)) BeginClipDrag(ctrl, CameraRecoilTrackIndex, DragMode.ResizeRight, e.mousePosition.x);
                else if (clipRect.Contains(e.mousePosition)) BeginClipDrag(ctrl, CameraRecoilTrackIndex, DragMode.MoveClip, e.mousePosition.x);
                else
                {
                    dragMode = DragMode.Playhead;
                    ScrubPlayhead(ctrl, e.mousePosition.x, timelineArea, totalDur);
                }
                e.Use();
                repaint?.Invoke();
            }
        }

        // 2e. 爆炸后云洞破开与陨石破云降临轨道（★ 陨石破云降临：体积云动态破洞 + 炽热金光 + 陨石俯冲）
        {
            var me = ctrl.meteorEmergence;
            float meY = outerRect.y + RulerHeight + (count + 4) * RowHeight + PostDividerGap;
            Rect rowRect = new Rect(outerRect.x, meY, outerRect.width, RowHeight);
            Rect headerRect = new Rect(outerRect.x, meY, labelColW, RowHeight);
            Rect laneRect = new Rect(timelineArea.x, meY, timelineArea.width, RowHeight);
            bool isSelected = (selectedTrack == MeteorEmergenceTrackIndex);

            if (e.type == EventType.Repaint)
            {
                Color rowBg = isSelected ? new Color(0.34f, 0.22f, 0.12f) : new Color(0.20f, 0.15f, 0.11f);
                EditorGUI.DrawRect(rowRect, rowBg);
                EditorGUI.DrawRect(new Rect(outerRect.x, meY + RowHeight - 1f, outerRect.width, 1f), new Color(0.10f, 0.10f, 0.12f));
            }

            Rect toggleRect = new Rect(headerRect.x + 4f, meY + 6f, 16f, 16f);
            bool newMeEnabled = GUI.Toggle(toggleRect, me.enabled, GUIContent.none);
            if (newMeEnabled != me.enabled)
            {
                Undo.RecordObject(ctrl, "Toggle Meteor Emergence Track");
                me.enabled = newMeEnabled;
                ctrl.Evaluate(ctrl.currentTime);
                EditorUtility.SetDirty(ctrl);
                SceneView.RepaintAll();
                EditorApplication.QueuePlayerLoopUpdate();
            }

            if (e.type == EventType.Repaint)
            {
                EditorGUI.DrawRect(new Rect(headerRect.x + 25f, meY + 10f, 6f, 8f), new Color(1.00f, 0.62f, 0.18f));
            }

            Rect nameRect = new Rect(headerRect.x + 36f, meY + 2f, labelColW - 40f, RowHeight - 4f);
            if (GUI.Button(nameRect, "★ 陨石破云降临", isSelected ? EditorStyles.boldLabel : EditorStyles.miniLabel))
            {
                selectedTrack = MeteorEmergenceTrackIndex;
                repaint?.Invoke();
            }

            float x0 = laneRect.x + Mathf.Clamp(me.startTime, 0f, totalDur) * pxPerSec;
            float x1 = laneRect.x + Mathf.Clamp(me.endTime, 0f, totalDur) * pxPerSec;
            float clipW = Mathf.Max(x1 - x0, 8f);
            Rect clipRect = new Rect(x0, meY + 3f, clipW, RowHeight - 6f);
            Rect leftHandle = new Rect(x0 - 3f, clipRect.y, HandleWidth + 3f, clipRect.height);
            Rect rightHandle = new Rect(x0 + clipW - HandleWidth, clipRect.y, HandleWidth + 3f, clipRect.height);

            EditorGUIUtility.AddCursorRect(leftHandle, MouseCursor.ResizeHorizontal);
            EditorGUIUtility.AddCursorRect(rightHandle, MouseCursor.ResizeHorizontal);
            EditorGUIUtility.AddCursorRect(new Rect(x0 + HandleWidth, clipRect.y, Mathf.Max(clipW - HandleWidth * 2f, 0f), clipRect.height), MouseCursor.MoveArrow);

            if (e.type == EventType.Repaint)
            {
                float alphaMul = me.enabled ? (isSelected ? 0.94f : 0.78f) : 0.24f;
                Color fillCol = new Color(0.56f, 0.28f, 0.08f, alphaMul);
                Color borderCol = isSelected ? Color.white : new Color(1.00f, 0.68f, 0.22f, alphaMul);

                EditorGUI.DrawRect(clipRect, fillCol);
                DrawMiniCurve(clipRect, me.eyeOpenCurve, new Color(1.00f, 0.88f, 0.50f, me.enabled ? 0.85f : 0.22f));

                EditorGUI.DrawRect(new Rect(clipRect.x, clipRect.y, 3f, clipRect.height), borderCol);
                EditorGUI.DrawRect(new Rect(clipRect.xMax - 3f, clipRect.y, 3f, clipRect.height), borderCol);
                EditorGUI.DrawRect(new Rect(clipRect.x, clipRect.y, clipRect.width, 1.5f), borderCol);
                EditorGUI.DrawRect(new Rect(clipRect.x, clipRect.yMax - 1.5f, clipRect.width, 1.5f), borderCol);

                if (clipRect.width > 56f)
                {
                    string timeLabel = $"{me.startTime:0.00} - {me.endTime:0.00}s";
                    var style = new GUIStyle(EditorStyles.miniBoldLabel)
                    {
                        alignment = TextAnchor.MiddleCenter,
                        normal = { textColor = me.enabled ? Color.white : new Color(1f, 1f, 1f, 0.45f) }
                    };
                    GUI.Label(clipRect, timeLabel, style);
                }
            }

            if (e.type == EventType.MouseDown && e.button == 0 && laneRect.Contains(e.mousePosition))
            {
                selectedTrack = MeteorEmergenceTrackIndex;
                if (leftHandle.Contains(e.mousePosition)) BeginClipDrag(ctrl, MeteorEmergenceTrackIndex, DragMode.ResizeLeft, e.mousePosition.x);
                else if (rightHandle.Contains(e.mousePosition)) BeginClipDrag(ctrl, MeteorEmergenceTrackIndex, DragMode.ResizeRight, e.mousePosition.x);
                else if (clipRect.Contains(e.mousePosition)) BeginClipDrag(ctrl, MeteorEmergenceTrackIndex, DragMode.MoveClip, e.mousePosition.x);
                else
                {
                    dragMode = DragMode.Playhead;
                    ScrubPlayhead(ctrl, e.mousePosition.x, timelineArea, totalDur);
                }
                e.Use();
                repaint?.Invoke();
            }
        }

        // 2f. YHSmoke 烟雾陨石独立轨道（★ YHSmoke 烟雾陨石：默认 1.55s 进入，独立控制显隐、粒子模拟与破云俯冲）
        {
            var yh = ctrl.yhSmokeTrack;
            float yhY = outerRect.y + RulerHeight + (count + 5) * RowHeight + PostDividerGap;
            Rect rowRect = new Rect(outerRect.x, yhY, outerRect.width, RowHeight);
            Rect headerRect = new Rect(outerRect.x, yhY, labelColW, RowHeight);
            Rect laneRect = new Rect(timelineArea.x, yhY, timelineArea.width, RowHeight);
            bool isSelected = (selectedTrack == YHSmokeTrackIndex);

            if (e.type == EventType.Repaint)
            {
                Color rowBg = isSelected ? new Color(0.18f, 0.29f, 0.34f) : new Color(0.13f, 0.18f, 0.21f);
                EditorGUI.DrawRect(rowRect, rowBg);
                EditorGUI.DrawRect(new Rect(outerRect.x, yhY + RowHeight - 1f, outerRect.width, 1f), new Color(0.10f, 0.10f, 0.12f));
            }

            Rect toggleRect = new Rect(headerRect.x + 4f, yhY + 6f, 16f, 16f);
            bool newYhEnabled = GUI.Toggle(toggleRect, yh.enabled, GUIContent.none);
            if (newYhEnabled != yh.enabled)
            {
                Undo.RecordObject(ctrl, "Toggle YHSmoke Track");
                yh.enabled = newYhEnabled;
                ctrl.Evaluate(ctrl.currentTime);
                EditorUtility.SetDirty(ctrl);
                SceneView.RepaintAll();
                EditorApplication.QueuePlayerLoopUpdate();
            }

            if (e.type == EventType.Repaint)
            {
                EditorGUI.DrawRect(new Rect(headerRect.x + 25f, yhY + 10f, 6f, 8f), new Color(0.56f, 0.84f, 0.92f));
            }

            Rect nameRect = new Rect(headerRect.x + 36f, yhY + 2f, labelColW - 40f, RowHeight - 4f);
            if (GUI.Button(nameRect, "★ YHSmoke 烟雾陨石", isSelected ? EditorStyles.boldLabel : EditorStyles.miniLabel))
            {
                selectedTrack = YHSmokeTrackIndex;
                repaint?.Invoke();
            }

            float x0 = laneRect.x + Mathf.Clamp(yh.startTime, 0f, totalDur) * pxPerSec;
            float x1 = laneRect.x + Mathf.Clamp(yh.endTime, 0f, totalDur) * pxPerSec;
            float clipW = Mathf.Max(x1 - x0, 8f);
            Rect clipRect = new Rect(x0, yhY + 3f, clipW, RowHeight - 6f);
            Rect leftHandle = new Rect(x0 - 3f, clipRect.y, HandleWidth + 3f, clipRect.height);
            Rect rightHandle = new Rect(x0 + clipW - HandleWidth, clipRect.y, HandleWidth + 3f, clipRect.height);

            EditorGUIUtility.AddCursorRect(leftHandle, MouseCursor.ResizeHorizontal);
            EditorGUIUtility.AddCursorRect(rightHandle, MouseCursor.ResizeHorizontal);
            EditorGUIUtility.AddCursorRect(new Rect(x0 + HandleWidth, clipRect.y, Mathf.Max(clipW - HandleWidth * 2f, 0f), clipRect.height), MouseCursor.MoveArrow);

            if (e.type == EventType.Repaint)
            {
                float alphaMul = yh.enabled ? (isSelected ? 0.94f : 0.78f) : 0.24f;
                Color fillCol = new Color(0.22f, 0.44f, 0.52f, alphaMul);
                Color borderCol = isSelected ? Color.white : new Color(0.60f, 0.88f, 0.96f, alphaMul);

                EditorGUI.DrawRect(clipRect, fillCol);
                if (yh.drivePlungeTrajectory)
                {
                    DrawMiniCurve(clipRect, yh.diveProgressCurve, new Color(1.00f, 0.82f, 0.48f, yh.enabled ? 0.88f : 0.22f));
                }

                EditorGUI.DrawRect(new Rect(clipRect.x, clipRect.y, 3f, clipRect.height), borderCol);
                EditorGUI.DrawRect(new Rect(clipRect.xMax - 3f, clipRect.y, 3f, clipRect.height), borderCol);
                EditorGUI.DrawRect(new Rect(clipRect.x, clipRect.y, clipRect.width, 1.5f), borderCol);
                EditorGUI.DrawRect(new Rect(clipRect.x, clipRect.yMax - 1.5f, clipRect.width, 1.5f), borderCol);

                if (clipRect.width > 56f)
                {
                    string timeLabel = $"{yh.startTime:0.00} - {yh.endTime:0.00}s";
                    var style = new GUIStyle(EditorStyles.miniBoldLabel)
                    {
                        alignment = TextAnchor.MiddleCenter,
                        normal = { textColor = yh.enabled ? Color.white : new Color(1f, 1f, 1f, 0.45f) }
                    };
                    GUI.Label(clipRect, timeLabel, style);
                }
            }

            if (e.type == EventType.MouseDown && e.button == 0 && laneRect.Contains(e.mousePosition))
            {
                selectedTrack = YHSmokeTrackIndex;
                if (leftHandle.Contains(e.mousePosition)) BeginClipDrag(ctrl, YHSmokeTrackIndex, DragMode.ResizeLeft, e.mousePosition.x);
                else if (rightHandle.Contains(e.mousePosition)) BeginClipDrag(ctrl, YHSmokeTrackIndex, DragMode.ResizeRight, e.mousePosition.x);
                else if (clipRect.Contains(e.mousePosition)) BeginClipDrag(ctrl, YHSmokeTrackIndex, DragMode.MoveClip, e.mousePosition.x);
                else
                {
                    dragMode = DragMode.Playhead;
                    ScrubPlayhead(ctrl, e.mousePosition.x, timelineArea, totalDur);
                }
                e.Use();
                repaint?.Invoke();
            }
        }

        // 2f2. 基于同一份 YHSmoke 实例化的伴随流星群轨道（★ 伴随流星群：统一真实距离 LOD + 严格 3D 直线环形流星雨）
        {
            var ms = ctrl.meteorSwarm;
            float msY = outerRect.y + RulerHeight + (count + 6) * RowHeight + PostDividerGap;
            Rect rowRect = new Rect(outerRect.x, msY, outerRect.width, RowHeight);
            Rect headerRect = new Rect(outerRect.x, msY, labelColW, RowHeight);
            Rect laneRect = new Rect(timelineArea.x, msY, timelineArea.width, RowHeight);
            bool isSelected = (selectedTrack == MeteorSwarmTrackIndex);

            if (e.type == EventType.Repaint)
            {
                Color rowBg = isSelected ? new Color(0.24f, 0.25f, 0.36f) : new Color(0.15f, 0.16f, 0.22f);
                EditorGUI.DrawRect(rowRect, rowBg);
                EditorGUI.DrawRect(new Rect(outerRect.x, msY + RowHeight - 1f, outerRect.width, 1f), new Color(0.10f, 0.10f, 0.12f));
            }

            Rect toggleRect = new Rect(headerRect.x + 4f, msY + 6f, 16f, 16f);
            bool newMsEnabled = GUI.Toggle(toggleRect, ms.enabled, GUIContent.none);
            if (newMsEnabled != ms.enabled)
            {
                Undo.RecordObject(ctrl, "Toggle Meteor Swarm Track");
                ms.enabled = newMsEnabled;
                ctrl.Evaluate(ctrl.currentTime);
                EditorUtility.SetDirty(ctrl);
                SceneView.RepaintAll();
                EditorApplication.QueuePlayerLoopUpdate();
            }

            if (e.type == EventType.Repaint)
            {
                EditorGUI.DrawRect(new Rect(headerRect.x + 25f, msY + 10f, 6f, 8f), new Color(0.76f, 0.66f, 1.00f));
            }

            Rect nameRect = new Rect(headerRect.x + 36f, msY + 2f, labelColW - 40f, RowHeight - 4f);
            if (GUI.Button(nameRect,"第一镜流星群",isSelected ? EditorStyles.boldLabel : EditorStyles.miniLabel))
            {
                selectedTrack = MeteorSwarmTrackIndex;
                repaint?.Invoke();
            }

            float x0 = laneRect.x + Mathf.Clamp(ms.startTime, 0f, totalDur) * pxPerSec;
            float x1 = laneRect.x + Mathf.Clamp(ms.endTime, 0f, totalDur) * pxPerSec;
            float clipW = Mathf.Max(x1 - x0, 8f);
            Rect clipRect = new Rect(x0, msY + 3f, clipW, RowHeight - 6f);
            Rect leftHandle = new Rect(x0 - 3f, clipRect.y, HandleWidth + 3f, clipRect.height);
            Rect rightHandle = new Rect(x0 + clipW - HandleWidth, clipRect.y, HandleWidth + 3f, clipRect.height);

            EditorGUIUtility.AddCursorRect(leftHandle, MouseCursor.ResizeHorizontal);
            EditorGUIUtility.AddCursorRect(rightHandle, MouseCursor.ResizeHorizontal);
            EditorGUIUtility.AddCursorRect(new Rect(x0 + HandleWidth, clipRect.y, Mathf.Max(clipW - HandleWidth * 2f, 0f), clipRect.height), MouseCursor.MoveArrow);

            if (e.type == EventType.Repaint)
            {
                float alphaMul = ms.enabled ? (isSelected ? 0.94f : 0.78f) : 0.24f;
                Color fillCol = new Color(0.36f, 0.30f, 0.56f, alphaMul);
                Color borderCol = isSelected ? Color.white : new Color(0.80f, 0.70f, 1.00f, alphaMul);

                EditorGUI.DrawRect(clipRect, fillCol);
                DrawMiniCurve(clipRect, ms.diveProgressCurve, new Color(1.00f, 0.84f, 0.56f, ms.enabled ? 0.88f : 0.22f));

                EditorGUI.DrawRect(new Rect(clipRect.x, clipRect.y, 3f, clipRect.height), borderCol);
                EditorGUI.DrawRect(new Rect(clipRect.xMax - 3f, clipRect.y, 3f, clipRect.height), borderCol);
                EditorGUI.DrawRect(new Rect(clipRect.x, clipRect.y, clipRect.width, 1.5f), borderCol);
                EditorGUI.DrawRect(new Rect(clipRect.x, clipRect.yMax - 1.5f, clipRect.width, 1.5f), borderCol);

                if (clipRect.width > 56f)
                {
                    string timeLabel = $"{ms.startTime:0.00} - {ms.endTime:0.00}s";
                    var style = new GUIStyle(EditorStyles.miniBoldLabel)
                    {
                        alignment = TextAnchor.MiddleCenter,
                        normal = { textColor = ms.enabled ? Color.white : new Color(1f, 1f, 1f, 0.45f) }
                    };
                    GUI.Label(clipRect, timeLabel, style);
                }
            }

            if (e.type == EventType.MouseDown && e.button == 0 && laneRect.Contains(e.mousePosition))
            {
                selectedTrack = MeteorSwarmTrackIndex;
                if (leftHandle.Contains(e.mousePosition)) BeginClipDrag(ctrl, MeteorSwarmTrackIndex, DragMode.ResizeLeft, e.mousePosition.x);
                else if (rightHandle.Contains(e.mousePosition)) BeginClipDrag(ctrl, MeteorSwarmTrackIndex, DragMode.ResizeRight, e.mousePosition.x);
                else if (clipRect.Contains(e.mousePosition)) BeginClipDrag(ctrl, MeteorSwarmTrackIndex, DragMode.MoveClip, e.mousePosition.x);
                else
                {
                    dragMode = DragMode.Playhead;
                    ScrubPlayhead(ctrl, e.mousePosition.x, timelineArea, totalDur);
                }
                e.Use();
                repaint?.Invoke();
            }
        }

        // 2g. 爆炸后屏幕空间巨型陨石轨道（★ 巨型陨石降临：按屏幕高度比例锁定云洞中央的独立陨石网格）
        {
            var gm = ctrl.giantMeteor;
            float gmY = outerRect.y + RulerHeight + (count + 7) * RowHeight + PostDividerGap;
            Rect rowRect = new Rect(outerRect.x, gmY, outerRect.width, RowHeight);
            Rect headerRect = new Rect(outerRect.x, gmY, labelColW, RowHeight);
            Rect laneRect = new Rect(timelineArea.x, gmY, timelineArea.width, RowHeight);
            bool isSelected = (selectedTrack == GiantMeteorTrackIndex);

            if (e.type == EventType.Repaint)
            {
                Color rowBg = isSelected ? new Color(0.36f, 0.17f, 0.16f) : new Color(0.21f, 0.13f, 0.13f);
                EditorGUI.DrawRect(rowRect, rowBg);
                EditorGUI.DrawRect(new Rect(outerRect.x, gmY + RowHeight - 1f, outerRect.width, 1f), new Color(0.10f, 0.10f, 0.12f));
            }

            Rect toggleRect = new Rect(headerRect.x + 4f, gmY + 6f, 16f, 16f);
            bool newGmEnabled = GUI.Toggle(toggleRect, gm.enabled, GUIContent.none);
            if (newGmEnabled != gm.enabled)
            {
                Undo.RecordObject(ctrl, "Toggle Giant Meteor Track");
                gm.enabled = newGmEnabled;
                ctrl.Evaluate(ctrl.currentTime);
                EditorUtility.SetDirty(ctrl);
                SceneView.RepaintAll();
                EditorApplication.QueuePlayerLoopUpdate();
            }

            if (e.type == EventType.Repaint)
            {
                EditorGUI.DrawRect(new Rect(headerRect.x + 25f, gmY + 10f, 6f, 8f), new Color(1.00f, 0.36f, 0.24f));
            }

            Rect nameRect = new Rect(headerRect.x + 36f, gmY + 2f, labelColW - 40f, RowHeight - 4f);
            if (GUI.Button(nameRect, "★ 巨型陨石降临", isSelected ? EditorStyles.boldLabel : EditorStyles.miniLabel))
            {
                selectedTrack = GiantMeteorTrackIndex;
                repaint?.Invoke();
            }

            float x0 = laneRect.x + Mathf.Clamp(gm.startTime, 0f, totalDur) * pxPerSec;
            float x1 = laneRect.x + Mathf.Clamp(gm.endTime, 0f, totalDur) * pxPerSec;
            float clipW = Mathf.Max(x1 - x0, 8f);
            Rect clipRect = new Rect(x0, gmY + 3f, clipW, RowHeight - 6f);
            Rect leftHandle = new Rect(x0 - 3f, clipRect.y, HandleWidth + 3f, clipRect.height);
            Rect rightHandle = new Rect(x0 + clipW - HandleWidth, clipRect.y, HandleWidth + 3f, clipRect.height);

            EditorGUIUtility.AddCursorRect(leftHandle, MouseCursor.ResizeHorizontal);
            EditorGUIUtility.AddCursorRect(rightHandle, MouseCursor.ResizeHorizontal);
            EditorGUIUtility.AddCursorRect(new Rect(x0 + HandleWidth, clipRect.y, Mathf.Max(clipW - HandleWidth * 2f, 0f), clipRect.height), MouseCursor.MoveArrow);

            if (e.type == EventType.Repaint)
            {
                float alphaMul = gm.enabled ? (isSelected ? 0.94f : 0.78f) : 0.24f;
                Color fillCol = new Color(0.62f, 0.20f, 0.14f, alphaMul);
                Color borderCol = isSelected ? Color.white : new Color(1.00f, 0.46f, 0.28f, alphaMul);

                EditorGUI.DrawRect(clipRect, fillCol);
                DrawMiniCurve(clipRect, gm.scaleMultiplierCurve, new Color(1.00f, 0.86f, 0.56f, gm.enabled ? 0.88f : 0.22f));

                EditorGUI.DrawRect(new Rect(clipRect.x, clipRect.y, 3f, clipRect.height), borderCol);
                EditorGUI.DrawRect(new Rect(clipRect.xMax - 3f, clipRect.y, 3f, clipRect.height), borderCol);
                EditorGUI.DrawRect(new Rect(clipRect.x, clipRect.y, clipRect.width, 1.5f), borderCol);
                EditorGUI.DrawRect(new Rect(clipRect.x, clipRect.yMax - 1.5f, clipRect.width, 1.5f), borderCol);

                if (clipRect.width > 56f)
                {
                    string timeLabel = $"{gm.startTime:0.00} - {gm.endTime:0.00}s";
                    var style = new GUIStyle(EditorStyles.miniBoldLabel)
                    {
                        alignment = TextAnchor.MiddleCenter,
                        normal = { textColor = gm.enabled ? Color.white : new Color(1f, 1f, 1f, 0.45f) }
                    };
                    GUI.Label(clipRect, timeLabel, style);
                }
            }

            if (e.type == EventType.MouseDown && e.button == 0 && laneRect.Contains(e.mousePosition))
            {
                selectedTrack = GiantMeteorTrackIndex;
                if (leftHandle.Contains(e.mousePosition)) BeginClipDrag(ctrl, GiantMeteorTrackIndex, DragMode.ResizeLeft, e.mousePosition.x);
                else if (rightHandle.Contains(e.mousePosition)) BeginClipDrag(ctrl, GiantMeteorTrackIndex, DragMode.ResizeRight, e.mousePosition.x);
                else if (clipRect.Contains(e.mousePosition)) BeginClipDrag(ctrl, GiantMeteorTrackIndex, DragMode.MoveClip, e.mousePosition.x);
                else
                {
                    dragMode = DragMode.Playhead;
                    ScrubPlayhead(ctrl, e.mousePosition.x, timelineArea, totalDur);
                }
                e.Use();
                repaint?.Invoke();
            }
        }

        // 2h. 爆炸后旮旯坡路颠簸晃动轨道（★ 陨石压境震荡：低频沉重不规则三轴摇摆 + 强气浪顿挫感）
        {
            var sw = ctrl.cameraBumpySway;
            float swY = outerRect.y + RulerHeight + (count + 8) * RowHeight + PostDividerGap;
            Rect rowRect = new Rect(outerRect.x, swY, outerRect.width, RowHeight);
            Rect headerRect = new Rect(outerRect.x, swY, labelColW, RowHeight);
            Rect laneRect = new Rect(timelineArea.x, swY, timelineArea.width, RowHeight);
            bool isSelected = (selectedTrack == CameraBumpySwayTrackIndex);

            if (e.type == EventType.Repaint)
            {
                Color rowBg = isSelected ? new Color(0.32f, 0.28f, 0.14f) : new Color(0.19f, 0.17f, 0.12f);
                EditorGUI.DrawRect(rowRect, rowBg);
                EditorGUI.DrawRect(new Rect(outerRect.x, swY + RowHeight - 1f, outerRect.width, 1f), new Color(0.10f, 0.10f, 0.12f));
            }

            Rect toggleRect = new Rect(headerRect.x + 4f, swY + 6f, 16f, 16f);
            bool newSwEnabled = GUI.Toggle(toggleRect, sw.enabled, GUIContent.none);
            if (newSwEnabled != sw.enabled)
            {
                Undo.RecordObject(ctrl, "Toggle Camera Bumpy Sway Track");
                sw.enabled = newSwEnabled;
                ctrl.Evaluate(ctrl.currentTime);
                EditorUtility.SetDirty(ctrl);
                SceneView.RepaintAll();
                EditorApplication.QueuePlayerLoopUpdate();
            }

            if (e.type == EventType.Repaint)
            {
                EditorGUI.DrawRect(new Rect(headerRect.x + 25f, swY + 10f, 6f, 8f), new Color(0.95f, 0.78f, 0.22f));
            }

            Rect nameRect = new Rect(headerRect.x + 36f, swY + 2f, labelColW - 40f, RowHeight - 4f);
            if (GUI.Button(nameRect, "★ 陨石压境震荡", isSelected ? EditorStyles.boldLabel : EditorStyles.miniLabel))
            {
                selectedTrack = CameraBumpySwayTrackIndex;
                repaint?.Invoke();
            }

            float x0 = laneRect.x + Mathf.Clamp(sw.startTime, 0f, totalDur) * pxPerSec;
            float x1 = laneRect.x + Mathf.Clamp(sw.endTime, 0f, totalDur) * pxPerSec;
            float clipW = Mathf.Max(x1 - x0, 8f);
            Rect clipRect = new Rect(x0, swY + 3f, clipW, RowHeight - 6f);
            Rect leftHandle = new Rect(x0 - 3f, clipRect.y, HandleWidth + 3f, clipRect.height);
            Rect rightHandle = new Rect(x0 + clipW - HandleWidth, clipRect.y, HandleWidth + 3f, clipRect.height);

            EditorGUIUtility.AddCursorRect(leftHandle, MouseCursor.ResizeHorizontal);
            EditorGUIUtility.AddCursorRect(rightHandle, MouseCursor.ResizeHorizontal);
            EditorGUIUtility.AddCursorRect(new Rect(x0 + HandleWidth, clipRect.y, Mathf.Max(clipW - HandleWidth * 2f, 0f), clipRect.height), MouseCursor.MoveArrow);

            if (e.type == EventType.Repaint)
            {
                float alphaMul = sw.enabled ? (isSelected ? 0.94f : 0.78f) : 0.24f;
                Color fillCol = new Color(0.56f, 0.44f, 0.12f, alphaMul);
                Color borderCol = isSelected ? Color.white : new Color(0.98f, 0.82f, 0.28f, alphaMul);

                EditorGUI.DrawRect(clipRect, fillCol);
                DrawMiniCurve(clipRect, sw.envelopeCurve, new Color(1.00f, 0.94f, 0.62f, sw.enabled ? 0.88f : 0.22f));

                EditorGUI.DrawRect(new Rect(clipRect.x, clipRect.y, 3f, clipRect.height), borderCol);
                EditorGUI.DrawRect(new Rect(clipRect.xMax - 3f, clipRect.y, 3f, clipRect.height), borderCol);
                EditorGUI.DrawRect(new Rect(clipRect.x, clipRect.y, clipRect.width, 1.5f), borderCol);
                EditorGUI.DrawRect(new Rect(clipRect.x, clipRect.yMax - 1.5f, clipRect.width, 1.5f), borderCol);

                if (clipRect.width > 56f)
                {
                    string timeLabel = $"{sw.startTime:0.00} - {sw.endTime:0.00}s";
                    var style = new GUIStyle(EditorStyles.miniBoldLabel)
                    {
                        alignment = TextAnchor.MiddleCenter,
                        normal = { textColor = sw.enabled ? Color.white : new Color(1f, 1f, 1f, 0.45f) }
                    };
                    GUI.Label(clipRect, timeLabel, style);
                }
            }

            if (e.type == EventType.MouseDown && e.button == 0 && laneRect.Contains(e.mousePosition))
            {
                selectedTrack = CameraBumpySwayTrackIndex;
                if (leftHandle.Contains(e.mousePosition)) BeginClipDrag(ctrl, CameraBumpySwayTrackIndex, DragMode.ResizeLeft, e.mousePosition.x);
                else if (rightHandle.Contains(e.mousePosition)) BeginClipDrag(ctrl, CameraBumpySwayTrackIndex, DragMode.ResizeRight, e.mousePosition.x);
                else if (clipRect.Contains(e.mousePosition)) BeginClipDrag(ctrl, CameraBumpySwayTrackIndex, DragMode.MoveClip, e.mousePosition.x);
                else
                {
                    dragMode = DragMode.Playhead;
                    ScrubPlayhead(ctrl, e.mousePosition.x, timelineArea, totalDur);
                }
                e.Use();
                repaint?.Invoke();
            }
        }

        // 2i. 陨石压境综合镜头后处理轨道（★ 陨石压境后处理：复用 Pass 1，默认 1.55 - 2.80s 径向速度模糊+色散 / 热浪畸变 / 暗角过曝 / 横向炫光+颗粒）
        for (int postRow = 0; postRow < 2; postRow++)
        {
            bool isGiant = postRow == 1;
            int postTrackIndex = isGiant ? GiantMeteorDescentPostTrackIndex : MeteorDescentPostTrackIndex;
            var mp = isGiant ? ctrl.giantMeteorDescentPost : ctrl.meteorDescentPost;
            if (mp == null) continue;
            float mpY = outerRect.y + RulerHeight + (count + 9 + postRow) * RowHeight + PostDividerGap;
            Rect rowRect = new Rect(outerRect.x, mpY, outerRect.width, RowHeight);
            Rect headerRect = new Rect(outerRect.x, mpY, labelColW, RowHeight);
            Rect laneRect = new Rect(timelineArea.x, mpY, timelineArea.width, RowHeight);
            bool isSelected = (selectedTrack == postTrackIndex);

            if (e.type == EventType.Repaint)
            {
                Color rowBg = isSelected ? new Color(0.36f, 0.20f, 0.14f) : new Color(0.22f, 0.14f, 0.12f);
                EditorGUI.DrawRect(rowRect, rowBg);
                EditorGUI.DrawRect(new Rect(outerRect.x, mpY + RowHeight - 1f, outerRect.width, 1f), new Color(0.10f, 0.10f, 0.12f));
            }

            Rect toggleRect = new Rect(headerRect.x + 4f, mpY + 6f, 16f, 16f);
            bool newMpEnabled = GUI.Toggle(toggleRect, mp.enabled, GUIContent.none);
            if (newMpEnabled != mp.enabled)
            {
                Undo.RecordObject(ctrl, "Toggle Meteor Descent Post Track");
                mp.enabled = newMpEnabled;
                ctrl.Evaluate(ctrl.currentTime);
                EditorUtility.SetDirty(ctrl);
                SceneView.RepaintAll();
                EditorApplication.QueuePlayerLoopUpdate();
            }

            if (e.type == EventType.Repaint)
            {
                EditorGUI.DrawRect(new Rect(headerRect.x + 25f, mpY + 10f, 6f, 8f), new Color(1.00f, 0.52f, 0.18f));
            }

            Rect nameRect = new Rect(headerRect.x + 36f, mpY + 2f, labelColW - 40f, RowHeight - 4f);
            if (GUI.Button(nameRect, isGiant ? "★ 巨型陨石坠落后处理" : "★ 陨石压境后处理", isSelected ? EditorStyles.boldLabel : EditorStyles.miniLabel))
            {
                selectedTrack = postTrackIndex;
                repaint?.Invoke();
            }

            float x0 = laneRect.x + Mathf.Clamp(mp.startTime, 0f, totalDur) * pxPerSec;
            float x1 = laneRect.x + Mathf.Clamp(mp.endTime, 0f, totalDur) * pxPerSec;
            float clipW = Mathf.Max(x1 - x0, 8f);
            Rect clipRect = new Rect(x0, mpY + 3f, clipW, RowHeight - 6f);
            Rect leftHandle = new Rect(x0 - 3f, clipRect.y, HandleWidth + 3f, clipRect.height);
            Rect rightHandle = new Rect(x0 + clipW - HandleWidth, clipRect.y, HandleWidth + 3f, clipRect.height);

            EditorGUIUtility.AddCursorRect(leftHandle, MouseCursor.ResizeHorizontal);
            EditorGUIUtility.AddCursorRect(rightHandle, MouseCursor.ResizeHorizontal);
            EditorGUIUtility.AddCursorRect(new Rect(x0 + HandleWidth, clipRect.y, Mathf.Max(clipW - HandleWidth * 2f, 0f), clipRect.height), MouseCursor.MoveArrow);

            if (e.type == EventType.Repaint)
            {
                float alphaMul = mp.enabled ? (isSelected ? 0.94f : 0.78f) : 0.24f;
                Color fillCol = new Color(0.64f, 0.28f, 0.10f, alphaMul);
                Color borderCol = isSelected ? Color.white : new Color(1.00f, 0.64f, 0.24f, alphaMul);

                EditorGUI.DrawRect(clipRect, fillCol);
                DrawMiniCurve(clipRect, mp.intensityCurve, new Color(1.00f, 0.88f, 0.52f, mp.enabled ? 0.85f : 0.22f));
                DrawMiniCurve(clipRect, mp.scorchCurve, new Color(1.00f, 0.56f, 0.34f, mp.enabled ? 0.85f : 0.22f));

                EditorGUI.DrawRect(new Rect(clipRect.x, clipRect.y, 3f, clipRect.height), borderCol);
                EditorGUI.DrawRect(new Rect(clipRect.xMax - 3f, clipRect.y, 3f, clipRect.height), borderCol);
                EditorGUI.DrawRect(new Rect(clipRect.x, clipRect.y, clipRect.width, 1.5f), borderCol);
                EditorGUI.DrawRect(new Rect(clipRect.x, clipRect.yMax - 1.5f, clipRect.width, 1.5f), borderCol);

                if (clipRect.width > 56f)
                {
                    string timeLabel = $"{mp.startTime:0.00} - {mp.endTime:0.00}s";
                    var style = new GUIStyle(EditorStyles.miniBoldLabel)
                    {
                        alignment = TextAnchor.MiddleCenter,
                        normal = { textColor = mp.enabled ? Color.white : new Color(1f, 1f, 1f, 0.45f) }
                    };
                    GUI.Label(clipRect, timeLabel, style);
                }
            }

            if (e.type == EventType.MouseDown && e.button == 0 && laneRect.Contains(e.mousePosition))
            {
                selectedTrack = postTrackIndex;
                if (leftHandle.Contains(e.mousePosition)) BeginClipDrag(ctrl, postTrackIndex, DragMode.ResizeLeft, e.mousePosition.x);
                else if (rightHandle.Contains(e.mousePosition)) BeginClipDrag(ctrl, postTrackIndex, DragMode.ResizeRight, e.mousePosition.x);
                else if (clipRect.Contains(e.mousePosition)) BeginClipDrag(ctrl, postTrackIndex, DragMode.MoveClip, e.mousePosition.x);
                else
                {
                    dragMode = DragMode.Playhead;
                    ScrubPlayhead(ctrl, e.mousePosition.x, timelineArea, totalDur);
                }
                e.Use();
                repaint?.Invoke();
            }
        }

        // 2l. 切场弧线拉镜相机轨（3.05s 硬切稍仰视 + 往后往下弧线退场 + 90° 广角）
        {
            var cp = ctrl.cameraCutPullback;
            float y = outerRect.y + RulerHeight + (count + 11) * RowHeight + PostDividerGap;
            Rect rowRect = new Rect(outerRect.x, y, outerRect.width, RowHeight);
            Rect headerRect = new Rect(outerRect.x, y, labelColW, RowHeight);
            Rect laneRect = new Rect(timelineArea.x, y, timelineArea.width, RowHeight);
            bool isSelected = (selectedTrack == CameraCutPullbackTrackIndex);

            if (e.type == EventType.Repaint)
            {
                Color rowBg = isSelected ? new Color(0.16f, 0.30f, 0.22f) : new Color(0.11f, 0.19f, 0.14f);
                EditorGUI.DrawRect(rowRect, rowBg);
                EditorGUI.DrawRect(new Rect(outerRect.x, y + RowHeight - 1f, outerRect.width, 1f), new Color(0.10f, 0.12f, 0.11f));
                EditorGUI.DrawRect(new Rect(headerRect.x + 24f, y + 10f, 6f, 8f), new Color(0.24f, 0.94f, 0.46f));
            }

            Rect toggleRect = new Rect(headerRect.x + 4f, y + 6f, 16f, 16f);
            bool newEnabled = GUI.Toggle(toggleRect, cp.enabled, GUIContent.none);
            if (newEnabled != cp.enabled)
            {
                Undo.RecordObject(ctrl, "Toggle Camera Cut Pullback Track");
                cp.enabled = newEnabled;
                ctrl.previewInEditMode = true;
                ctrl.Evaluate(ctrl.currentTime);
                EditorUtility.SetDirty(ctrl);
                SceneView.RepaintAll();
                EditorApplication.QueuePlayerLoopUpdate();
            }

            Rect nameRect = new Rect(headerRect.x + 34f, y + 2f, labelColW - 38f, RowHeight - 4f);
            if (GUI.Button(nameRect, "★ 切场弧线拉镜", isSelected ? EditorStyles.boldLabel : EditorStyles.miniLabel))
            {
                selectedTrack = CameraCutPullbackTrackIndex;
                repaint?.Invoke();
            }

            float x0 = laneRect.x + Mathf.Clamp(cp.startTime, 0f, totalDur) * pxPerSec;
            float x1 = laneRect.x + Mathf.Clamp(cp.endTime, 0f, totalDur) * pxPerSec;
            float clipW = Mathf.Max(x1 - x0, 8f);
            Rect clipRect = new Rect(x0, y + 3f, clipW, RowHeight - 6f);
            Rect leftHandle = new Rect(x0 - 3f, clipRect.y, HandleWidth + 3f, clipRect.height);
            Rect rightHandle = new Rect(x0 + clipW - HandleWidth, clipRect.y, HandleWidth + 3f, clipRect.height);

            EditorGUIUtility.AddCursorRect(leftHandle, MouseCursor.ResizeHorizontal);
            EditorGUIUtility.AddCursorRect(rightHandle, MouseCursor.ResizeHorizontal);
            EditorGUIUtility.AddCursorRect(new Rect(x0 + HandleWidth, clipRect.y, Mathf.Max(clipW - HandleWidth * 2f, 0f), clipRect.height), MouseCursor.MoveArrow);

            if (e.type == EventType.Repaint)
            {
                float alphaMul = cp.enabled ? (isSelected ? 0.94f : 0.78f) : 0.24f;
                Color fillCol = new Color(0.12f, 0.50f, 0.24f, alphaMul);
                Color borderCol = isSelected ? Color.white : new Color(0.30f, 0.96f, 0.50f, alphaMul);

                EditorGUI.DrawRect(clipRect, fillCol);
                DrawMiniCurve(clipRect, cp.motionCurve, new Color(0.70f, 1.00f, 0.76f, cp.enabled ? 0.88f : 0.22f));
                DrawMiniCurve(clipRect, cp.fovCurve, new Color(0.55f, 0.90f, 1.00f, cp.enabled ? 0.72f : 0.20f));

                EditorGUI.DrawRect(new Rect(clipRect.x, clipRect.y, 3f, clipRect.height), borderCol);
                EditorGUI.DrawRect(new Rect(clipRect.xMax - 3f, clipRect.y, 3f, clipRect.height), borderCol);
                EditorGUI.DrawRect(new Rect(clipRect.x, clipRect.y, clipRect.width, 1.5f), borderCol);
                EditorGUI.DrawRect(new Rect(clipRect.x, clipRect.yMax - 1.5f, clipRect.width, 1.5f), borderCol);

                if (clipRect.width > 56f)
                {
                    string timeLabel = $"{cp.startTime:0.00} - {cp.endTime:0.00}s";
                    var style = new GUIStyle(EditorStyles.miniBoldLabel)
                    {
                        alignment = TextAnchor.MiddleCenter,
                        normal = { textColor = cp.enabled ? Color.white : new Color(1f, 1f, 1f, 0.45f) }
                    };
                    GUI.Label(clipRect, timeLabel, style);
                }
            }

            if (e.type == EventType.MouseDown && e.button == 0 && laneRect.Contains(e.mousePosition))
            {
                selectedTrack = CameraCutPullbackTrackIndex;
                if (leftHandle.Contains(e.mousePosition)) BeginClipDrag(ctrl, CameraCutPullbackTrackIndex, DragMode.ResizeLeft, e.mousePosition.x);
                else if (rightHandle.Contains(e.mousePosition)) BeginClipDrag(ctrl, CameraCutPullbackTrackIndex, DragMode.ResizeRight, e.mousePosition.x);
                else if (clipRect.Contains(e.mousePosition)) BeginClipDrag(ctrl, CameraCutPullbackTrackIndex, DragMode.MoveClip, e.mousePosition.x);
                else
                {
                    dragMode = DragMode.Playhead;
                    ScrubPlayhead(ctrl, e.mousePosition.x, timelineArea, totalDur);
                }
                e.Use();
                repaint?.Invoke();
            }
        }

        //--------------------第二镜陨石雨与砸地--------------------
        for (int row = 0; row < 2; row++)
        {
            var track = ctrl.Stage2Rain;
            bool isImpact = row == 1;
            int rowIndex = isImpact ? Stage2ImpactTrackIndex : Stage2RainTrackIndex;
            string title = isImpact ? "第二镜陨石砸地" : "第二镜陨石雨";
            int amount = isImpact ? track.ImpactCount : track.Total - track.ImpactCount;
            bool rowEnabled = isImpact ? track.impact.enabled : track.enabled;
            float y = outerRect.y + RulerHeight + (count + 12 + row) * RowHeight + PostDividerGap;
            bool selected = selectedTrack == rowIndex;
            float start, end;
            if (isImpact) ctrl.GetStage2ImpactRange(out start,out end);
            else ctrl.GetStage2RainRange(out start,out end);
            float x = timelineArea.x + start * pxPerSec;
            Rect lane = new Rect(timelineArea.x,y,timelineArea.width,RowHeight);
            Rect clip = new Rect(x,y + 3f,Mathf.Max(1f,(end - start) * pxPerSec),RowHeight - 6f);
            float grip = Mathf.Min(HandleWidth,clip.width * 0.25f);
            Rect leftHandle = new Rect(x - 3f,clip.y,grip + 3f,clip.height);
            Rect rightHandle = new Rect(clip.xMax - grip,clip.y,grip + 3f,clip.height);
            EditorGUIUtility.AddCursorRect(leftHandle,MouseCursor.ResizeHorizontal);
            EditorGUIUtility.AddCursorRect(rightHandle,MouseCursor.ResizeHorizontal);
            EditorGUIUtility.AddCursorRect(new Rect(x + grip,clip.y,clip.width - grip * 2f,clip.height),MouseCursor.MoveArrow);
            if (e.type == EventType.Repaint)
            {
                Color accent = isImpact ? new Color(1f,0.76f,0.24f) : new Color(1f,0.54f,0.22f);
                if (selected) EditorGUI.DrawRect(new Rect(outerRect.x,y,outerRect.width,RowHeight),new Color(0.32f,0.23f,0.18f));
                EditorGUI.DrawRect(new Rect(outerRect.x + 25f,y + 10f,6f,8f),accent);
                bool visible = rowEnabled && ctrl.cameraCutPullback.enabled && amount > 0;
                EditorGUI.DrawRect(clip,visible ? (isImpact ? new Color(0.65f,0.43f,0.09f) : new Color(0.70f,0.32f,0.13f)) : new Color(0.28f,0.26f,0.25f));
                if (selected) EditorGUI.DrawRect(new Rect(x,clip.y,clip.width,2f),accent);
                EditorGUI.DrawRect(new Rect(x,clip.y,Mathf.Min(grip,3f),clip.height),accent);
                EditorGUI.DrawRect(new Rect(clip.xMax - Mathf.Min(grip,3f),clip.y,Mathf.Min(grip,3f),clip.height),accent);
                if (clip.width > 45f) GUI.Label(clip,clip.width > 135f ? $"  {start:0.00} - {end:0.00}s  ·  {amount} 颗" : $"  {amount} 颗",EditorStyles.miniBoldLabel);
            }
            bool enabled = GUI.Toggle(new Rect(outerRect.x + 4f,y + 6f,16f,16f),rowEnabled,GUIContent.none);
            if (enabled != rowEnabled)
            {
                Undo.RecordObject(ctrl,"切换" + title);
                if (isImpact) track.impact.enabled = enabled;
                else track.enabled = enabled;
                ctrl.RefreshStage2Rain();
                ctrl.Evaluate(ctrl.currentTime);
                EditorUtility.SetDirty(ctrl);
                SceneView.RepaintAll();
                EditorApplication.QueuePlayerLoopUpdate();
                repaint?.Invoke();
            }
            Rect name = new Rect(outerRect.x + 36f,y + 2f,labelColW - 36f,RowHeight - 4f);
            if (GUI.Button(name,title,selected ? EditorStyles.boldLabel : EditorStyles.miniLabel) || (e.type == EventType.MouseDown && e.button == 0 && lane.Contains(e.mousePosition)))
            {
                selectedTrack = rowIndex;
                if (e.type == EventType.MouseDown)
                {
                    if (leftHandle.Contains(e.mousePosition)) BeginClipDrag(ctrl,rowIndex,DragMode.ResizeLeft,e.mousePosition.x);
                    else if (rightHandle.Contains(e.mousePosition)) BeginClipDrag(ctrl,rowIndex,DragMode.ResizeRight,e.mousePosition.x);
                    else if (clip.Contains(e.mousePosition)) BeginClipDrag(ctrl,rowIndex,DragMode.MoveClip,e.mousePosition.x);
                    else
                    {
                        dragMode = DragMode.Playhead;
                        ScrubPlayhead(ctrl,e.mousePosition.x,timelineArea,totalDur);
                    }
                    e.Use();
                }
                repaint?.Invoke();
            }
        }

        //--------------------第三镜主陨石压顶--------------------
        {
            var gm = ctrl.giantMeteor;
            const int rowIndex = Stage3MeteorTrackIndex;
            const string title = "第三镜主陨石压顶";
            bool rowEnabled = gm.stage3Enabled;
            float y = outerRect.y + RulerHeight + (count + 14) * RowHeight + PostDividerGap;
            bool selected = selectedTrack == rowIndex;
            float start = gm.stage3StartTime, end = Mathf.Max(gm.stage3EndTime, start + 0.05f);
            float x = timelineArea.x + start * pxPerSec;
            Rect lane = new Rect(timelineArea.x,y,timelineArea.width,RowHeight);
            Rect clip = new Rect(x,y + 3f,Mathf.Max(1f,(end - start) * pxPerSec),RowHeight - 6f);
            float grip = Mathf.Min(HandleWidth,clip.width * 0.25f);
            Rect leftHandle = new Rect(x - 3f,clip.y,grip + 3f,clip.height);
            Rect rightHandle = new Rect(clip.xMax - grip,clip.y,grip + 3f,clip.height);
            EditorGUIUtility.AddCursorRect(leftHandle,MouseCursor.ResizeHorizontal);
            EditorGUIUtility.AddCursorRect(rightHandle,MouseCursor.ResizeHorizontal);
            EditorGUIUtility.AddCursorRect(new Rect(x + grip,clip.y,clip.width - grip * 2f,clip.height),MouseCursor.MoveArrow);
            if (e.type == EventType.Repaint)
            {
                Color accent = new Color(1f,0.46f,0.35f);
                if (selected) EditorGUI.DrawRect(new Rect(outerRect.x,y,outerRect.width,RowHeight),new Color(0.36f,0.17f,0.16f));
                EditorGUI.DrawRect(new Rect(outerRect.x + 25f,y + 10f,6f,8f),accent);
                EditorGUI.DrawRect(clip,rowEnabled && gm.enabled ? new Color(0.64f,0.21f,0.16f) : new Color(0.28f,0.26f,0.25f));
                if (selected) EditorGUI.DrawRect(new Rect(x,clip.y,clip.width,2f),accent);
                EditorGUI.DrawRect(new Rect(x,clip.y,Mathf.Min(grip,3f),clip.height),accent);
                EditorGUI.DrawRect(new Rect(clip.xMax - Mathf.Min(grip,3f),clip.y,Mathf.Min(grip,3f),clip.height),accent);
                if (clip.width > 90f) GUI.Label(clip,$"  {start:0.00} - {end:0.00}s",EditorStyles.miniBoldLabel);
            }
            bool enabled = GUI.Toggle(new Rect(outerRect.x + 4f,y + 6f,16f,16f),rowEnabled,GUIContent.none);
            if (enabled != rowEnabled)
            {
                Undo.RecordObject(ctrl,"切换" + title);
                gm.stage3Enabled = enabled;
                ctrl.previewInEditMode = true;
                selectedTrack = rowIndex;
                ctrl.Evaluate(ctrl.currentTime);
                EditorUtility.SetDirty(ctrl);
                SceneView.RepaintAll();
                EditorApplication.QueuePlayerLoopUpdate();
                repaint?.Invoke();
            }
            Rect name = new Rect(outerRect.x + 36f,y + 2f,labelColW - 36f,RowHeight - 4f);
            if (GUI.Button(name,title,selected ? EditorStyles.boldLabel : EditorStyles.miniLabel) || (e.type == EventType.MouseDown && e.button == 0 && lane.Contains(e.mousePosition)))
            {
                selectedTrack = rowIndex;
                if (e.type == EventType.MouseDown)
                {
                    if (leftHandle.Contains(e.mousePosition)) BeginClipDrag(ctrl,rowIndex,DragMode.ResizeLeft,e.mousePosition.x);
                    else if (rightHandle.Contains(e.mousePosition)) BeginClipDrag(ctrl,rowIndex,DragMode.ResizeRight,e.mousePosition.x);
                    else if (clip.Contains(e.mousePosition)) BeginClipDrag(ctrl,rowIndex,DragMode.MoveClip,e.mousePosition.x);
                    else
                    {
                        dragMode = DragMode.Playhead;
                        ScrubPlayhead(ctrl,e.mousePosition.x,timelineArea,totalDur);
                    }
                    e.Use();
                }
                repaint?.Invoke();
            }
        }

        // 3. 顶部标尺点击拖拽播放头
        if (e.type == EventType.MouseDown && e.button == 0 && rulerRect.Contains(e.mousePosition))
        {
            dragMode = DragMode.Playhead;
            ScrubPlayhead(ctrl, e.mousePosition.x, timelineArea, totalDur);
            e.Use();
            repaint?.Invoke();
        }

        // 4. 拖拽更新（支持按住 Shift 按 0.05s 对齐）
        if (dragMode != DragMode.None)
        {
            if (e.type == EventType.MouseDrag)
            {
                if (dragMode == DragMode.Playhead)
                {
                    ScrubPlayhead(ctrl, e.mousePosition.x, timelineArea, totalDur);
                }
                else if (draggingTrack == SpaceCollapseTrackIndex || draggingTrack == ImpactTrackIndex || draggingTrack == BlackHoleTrackIndex || draggingTrack == CameraRecoilTrackIndex || draggingTrack == MeteorEmergenceTrackIndex || draggingTrack == YHSmokeTrackIndex || draggingTrack == MeteorSwarmTrackIndex || draggingTrack == GiantMeteorTrackIndex || draggingTrack == CameraBumpySwayTrackIndex || draggingTrack == MeteorDescentPostTrackIndex || draggingTrack == GiantMeteorDescentPostTrackIndex || draggingTrack == CameraCutPullbackTrackIndex || draggingTrack == Stage2RainTrackIndex || draggingTrack == Stage2ImpactTrackIndex || draggingTrack == Stage3MeteorTrackIndex || (draggingTrack >= 0 && draggingTrack < ctrl.tracks.Count))
                {
                    float deltaSec = (e.mousePosition.x - dragStartMouseX) / pxPerSec;
                    float snap = e.shift ? 0.05f : 0.01f;
                    float maxDragBound = Mathf.Max(totalDur, dragOrigEnd);
                    float minClipLength = draggingTrack == Stage3MeteorTrackIndex ? 0.05f : 0.03f;

                    float newStart = dragOrigStart;
                    float newEnd = dragOrigEnd;
                    if (dragMode == DragMode.MoveClip)
                    {
                        float len = dragOrigEnd - dragOrigStart;
                        newStart = Mathf.Clamp(SnapTime(dragOrigStart + deltaSec, snap), 0f, Mathf.Max(0f, maxDragBound - len));
                        newEnd = newStart + len;
                    }
                    else if (dragMode == DragMode.ResizeLeft)
                    {
                        newStart = Mathf.Clamp(SnapTime(dragOrigStart + deltaSec, snap), 0f, dragOrigEnd - minClipLength);
                    }
                    else if (dragMode == DragMode.ResizeRight)
                    {
                        newEnd = Mathf.Clamp(SnapTime(dragOrigEnd + deltaSec, snap), dragOrigStart + minClipLength, maxDragBound);
                    }

                    if (draggingTrack == SpaceCollapseTrackIndex)
                    {
                        ctrl.spaceCollapsePost.startTime = newStart;
                        ctrl.spaceCollapsePost.endTime = newEnd;
                    }
                    else if (draggingTrack == ImpactTrackIndex)
                    {
                        ctrl.impactPost.startTime = newStart;
                        ctrl.impactPost.endTime = newEnd;
                    }
                    else if (draggingTrack == BlackHoleTrackIndex)
                    {
                        ctrl.blackHolePost.startTime = newStart;
                        ctrl.blackHolePost.endTime = newEnd;
                    }
                    else if (draggingTrack == CameraRecoilTrackIndex)
                    {
                        ctrl.cameraRecoil.startTime = newStart;
                        ctrl.cameraRecoil.endTime = newEnd;
                    }
                    else if (draggingTrack == MeteorEmergenceTrackIndex)
                    {
                        ctrl.meteorEmergence.startTime = newStart;
                        ctrl.meteorEmergence.endTime = newEnd;
                    }
                    else if (draggingTrack == YHSmokeTrackIndex)
                    {
                        ctrl.yhSmokeTrack.startTime = newStart;
                        ctrl.yhSmokeTrack.endTime = newEnd;
                    }
                    else if (draggingTrack == MeteorSwarmTrackIndex)
                    {
                        ctrl.meteorSwarm.startTime = newStart;
                        ctrl.meteorSwarm.endTime = newEnd;
                    }
                    else if (draggingTrack == Stage3MeteorTrackIndex)
                    {
                        ctrl.giantMeteor.stage3StartTime = newStart;
                        ctrl.giantMeteor.stage3EndTime = newEnd;
                    }
                    else if (draggingTrack == GiantMeteorTrackIndex)
                    {
                        ctrl.giantMeteor.startTime = newStart;
                        ctrl.giantMeteor.endTime = newEnd;
                    }
                    else if (draggingTrack == CameraBumpySwayTrackIndex)
                    {
                        ctrl.cameraBumpySway.startTime = newStart;
                        ctrl.cameraBumpySway.endTime = newEnd;
                    }
                    else if (draggingTrack == MeteorDescentPostTrackIndex || draggingTrack == GiantMeteorDescentPostTrackIndex)
                    {
                        var post = draggingTrack == GiantMeteorDescentPostTrackIndex ? ctrl.giantMeteorDescentPost : ctrl.meteorDescentPost;
                        post.startTime = newStart;
                        post.endTime = newEnd;
                    }
                    else if (draggingTrack == Stage2ImpactTrackIndex)
                    {
                        Undo.RecordObject(ctrl,"调整第二镜陨石砸地时间");
                        var track = ctrl.Stage2Rain;
                        track.impactStartTime = newStart;
                        track.impactEndTime = newEnd;
                    }
                    else if (draggingTrack == Stage2RainTrackIndex)
                    {
                        Undo.RecordObject(ctrl,"调整第二镜陨石雨时间");
                        var rainTrack = ctrl.Stage2Rain;
                        rainTrack.customTiming = true;
                        rainTrack.startTime = newStart;
                        rainTrack.endTime = newEnd;
                    }
                    else if (draggingTrack == CameraCutPullbackTrackIndex)
                    {
                        ctrl.cameraCutPullback.startTime = newStart;
                        ctrl.cameraCutPullback.endTime = newEnd;
                    }
                    else
                    {
                        ctrl.tracks[draggingTrack].startTime = newStart;
                        ctrl.tracks[draggingTrack].endTime = newEnd;
                    }

                    ctrl.previewInEditMode = true;
                    ctrl.Evaluate(ctrl.currentTime);
                    EditorUtility.SetDirty(ctrl);
                    SceneView.RepaintAll();
                    EditorApplication.QueuePlayerLoopUpdate();
                }

                e.Use();
                repaint?.Invoke();
            }
            else if (e.type == EventType.MouseUp || e.rawType == EventType.MouseUp)
            {
                dragMode = DragMode.None;
                draggingTrack = -1;
                e.Use();
                repaint?.Invoke();
            }
        }

        // 5. 阶段一硬切标线（青白色竖线）+ 贯穿全部轨道的红色播放头竖线（Playhead）
        if (e.type == EventType.Repaint)
        {
            if (ctrl.stageCutTime > 0.001f && ctrl.stageCutTime < totalDur)
            {
                float cutX = timelineArea.x + ctrl.stageCutTime * pxPerSec;
                EditorGUI.DrawRect(new Rect(cutX - 0.75f, outerRect.y, 1.5f, outerRect.height), new Color(0.35f, 0.95f, 1f, 0.78f));
            }

            if (ctrl.previewLoopRange)
            {
                Vector2 range = ctrl.PreviewBounds;
                float left = timelineArea.x + range.x * pxPerSec, right = timelineArea.x + range.y * pxPerSec;
                Color accent = new Color(1f,0.73f,0.24f,0.95f);
                EditorGUI.DrawRect(new Rect(left,rulerRect.yMax - 3f,right - left,3f),accent);
                EditorGUI.DrawRect(new Rect(left,outerRect.y,1.5f,outerRect.height),accent);
                EditorGUI.DrawRect(new Rect(right - 1.5f,outerRect.y,1.5f,outerRect.height),accent);
            }
            float playX = timelineArea.x + Mathf.Clamp(ctrl.currentTime, 0f, totalDur) * pxPerSec;
            EditorGUI.DrawRect(new Rect(playX - 1f, outerRect.y, 2f, outerRect.height), new Color(1f, 0.28f, 0.35f, 0.95f));
            EditorGUI.DrawRect(new Rect(playX - 5f, outerRect.y, 10f, 8f), new Color(1f, 0.32f, 0.38f, 1f));
        }
    }

    private void DrawSelectedTrackDetail(BurstSequenceController ctrl, System.Action repaint)
    {
        if (selectedTrack == SpaceCollapseTrackIndex)
        {
            DrawSpaceCollapsePostDetail(ctrl, repaint);
            return;
        }
        if (selectedTrack == ImpactTrackIndex)
        {
            DrawImpactPostDetail(ctrl, repaint);
            return;
        }
        if (selectedTrack == BlackHoleTrackIndex)
        {
            DrawBlackHolePostDetail(ctrl, repaint);
            return;
        }
        if (selectedTrack == CameraRecoilTrackIndex)
        {
            DrawCameraRecoilDetail(ctrl, repaint);
            return;
        }
        if (selectedTrack == MeteorEmergenceTrackIndex)
        {
            DrawMeteorEmergenceDetail(ctrl, repaint);
            return;
        }
        if (selectedTrack == YHSmokeTrackIndex)
        {
            DrawYHSmokeDetail(ctrl, repaint);
            return;
        }
        if (selectedTrack == Stage2ImpactTrackIndex)
        {
            DrawStage2Impact(ctrl,repaint);
            return;
        }
        if (selectedTrack == Stage2RainTrackIndex)
        {
            DrawStage2Rain(ctrl,repaint);
            return;
        }
        if (selectedTrack == MeteorSwarmTrackIndex)
        {
            DrawMeteorSwarmDetail(ctrl, repaint);
            return;
        }
        if (selectedTrack == Stage3MeteorTrackIndex)
        {
            DrawStage3MeteorDetail(ctrl, repaint);
            return;
        }
        if (selectedTrack == GiantMeteorTrackIndex)
        {
            DrawGiantMeteorDetail(ctrl, repaint);
            return;
        }
        if (selectedTrack == CameraBumpySwayTrackIndex)
        {
            DrawCameraBumpySwayDetail(ctrl, repaint);
            return;
        }
        if (selectedTrack == MeteorDescentPostTrackIndex || selectedTrack == GiantMeteorDescentPostTrackIndex)
        {
            DrawMeteorDescentPostDetail(ctrl, repaint, selectedTrack == GiantMeteorDescentPostTrackIndex);
            return;
        }
        if (selectedTrack == CameraCutPullbackTrackIndex)
        {
            DrawCameraCutPullbackDetail(ctrl, repaint);
            return;
        }

        var track = ctrl.tracks[selectedTrack];
        if (track == null) return;

        using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                Color c = GetTrackColor(track.kind);
                Rect badge = GUILayoutUtility.GetRect(8f, 18f, GUILayout.Width(8f));
                if (Event.current.type == EventType.Repaint) EditorGUI.DrawRect(badge, c);

                EditorGUILayout.LabelField($"当前选中：{track.label}", EditorStyles.boldLabel);
                GUILayout.FlexibleSpace();
                if (track.targetRenderer != null && GUILayout.Button("定位物体", EditorStyles.miniButton, GUILayout.Width(60)))
                {
                    EditorGUIUtility.PingObject(track.targetRenderer.gameObject);
                }
            }

            EditorGUI.BeginChangeCheck();
            Renderer newRenderer = (Renderer)EditorGUILayout.ObjectField("绑定特效 Renderer", track.targetRenderer, typeof(Renderer), true);

            // 双端范围滑条 + 精确数字框（若轨道结束时间大于当前总时长，保留原上限绝不强行压扁速度）
            float s = track.startTime;
            float end = track.endTime;
            float sliderMax = Mathf.Max(ctrl.totalDuration, end, 0.2f);
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.PrefixLabel("起止时间 (s)");
                s = EditorGUILayout.FloatField(s, GUILayout.Width(48));
                EditorGUILayout.MinMaxSlider(ref s, ref end, 0f, sliderMax);
                end = EditorGUILayout.FloatField(end, GUILayout.Width(48));
            }
            s = Mathf.Clamp(s, 0f, Mathf.Max(0f, sliderMax - 0.04f));
            end = Mathf.Clamp(end, s + 0.04f, Mathf.Max(sliderMax, end));

            AnimationCurve newCurve = EditorGUILayout.CurveField("进度 / 强度曲线", track.valueCurve, GetTrackColor(track.kind), new Rect(0f, 0f, 1f, 1.5f), GUILayout.Height(36));

            bool newHide;
            float newFadeOut = track.overrideEndFadeOut;
            using (new EditorGUILayout.HorizontalScope())
            {
                newHide = EditorGUILayout.ToggleLeft("区间外自动隐藏", track.hideOutsideWindow, GUILayout.Width(120));
                if (track.kind == BurstSequenceController.LayerKind.HollowStarImplosion
                    || track.kind == BurstSequenceController.LayerKind.BurstLightBeams)
                {
                    EditorGUIUtility.labelWidth = 76f;
                    newFadeOut = EditorGUILayout.Slider("末段淡出区间", track.overrideEndFadeOut, 0f, 0.5f);
                    EditorGUIUtility.labelWidth = 0f;
                }
            }

            if (EditorGUI.EndChangeCheck())
            {
                Undo.RecordObject(ctrl, "Edit Selected Burst Track");
                track.targetRenderer = newRenderer;
                track.startTime = Mathf.Round(s * 100f) * 0.01f;
                track.endTime = Mathf.Round(end * 100f) * 0.01f;
                track.valueCurve = newCurve;
                track.hideOutsideWindow = newHide;
                track.overrideEndFadeOut = newFadeOut;
                ctrl.previewInEditMode = true;
                ctrl.Evaluate(ctrl.currentTime);
                EditorUtility.SetDirty(ctrl);
                SceneView.RepaintAll();
                repaint?.Invoke();
            }
        }
    }

    private void DrawImpactPostDetail(BurstSequenceController ctrl, System.Action repaint)
    {
        var post = ctrl.impactPost;
        if (post == null) return;

        using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                Rect badge = GUILayoutUtility.GetRect(8f, 18f, GUILayout.Width(8f));
                if (Event.current.type == EventType.Repaint) EditorGUI.DrawRect(badge, new Color(1.0f, 0.85f, 0.35f));
                EditorGUILayout.LabelField("当前选中：★ 冲击帧屏幕后处理 (URP Impact Frame)", EditorStyles.boldLabel);
            }

            EditorGUILayout.HelpBox("请在 URP-HighFidelity-Renderer 上 Add Renderer Feature -> Burst Impact Renderer Feature；拖入 Directional Scratch 贴图即可实时联动。", MessageType.None);

            EditorGUI.BeginChangeCheck();

            float s = post.startTime;
            float end = post.endTime;
            float sliderMax = Mathf.Max(ctrl.totalDuration, end, 0.2f);
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.PrefixLabel("起止时间 (s)");
                s = EditorGUILayout.FloatField(s, GUILayout.Width(48));
                EditorGUILayout.MinMaxSlider(ref s, ref end, 0f, sliderMax);
                end = EditorGUILayout.FloatField(end, GUILayout.Width(48));
            }
            s = Mathf.Clamp(s, 0f, Mathf.Max(0f, sliderMax - 0.03f));
            end = Mathf.Clamp(end, s + 0.03f, Mathf.Max(sliderMax, end));

            AnimationCurve newIntCurve = EditorGUILayout.CurveField("黑白/整体强度曲线(白)", post.intensityCurve, Color.white, new Rect(0f, 0f, 1f, 1.05f), GUILayout.Height(32));
            AnimationCurve newWarpCurve = EditorGUILayout.CurveField("锯齿拉丝扭曲曲线(青)", post.warpCurve, new Color(0.35f, 0.95f, 1f), new Rect(0f, 0f, 1f, 1.05f), GUILayout.Height(32));

            Texture2D newScratch = (Texture2D)EditorGUILayout.ObjectField("Directional Scratch 贴图", post.scratchTexture, typeof(Texture2D), false);

            bool newFollow;
            bool newUseVol;
            using (new EditorGUILayout.HorizontalScope())
            {
                newFollow = EditorGUILayout.ToggleLeft("自动追踪爆心坐标", post.followControllerCenter, GUILayout.Width(138));
                newUseVol = EditorGUILayout.ToggleLeft("样式改读场景 Volume", post.useVolumeStyle, GUILayout.Width(148));
            }

            float newRadWarp = post.radialWarpStrength;
            float newBeamJag = post.beamEdgeJagged;
            float newAngTile = post.angularTiling;
            float newRadTile = post.radialTiling;
            float newSharp = post.spikeSharpness;
            float newPlanar = post.planarDirectionalMix;
            float newProtectR = post.innerProtectRadius;
            float newBlur = post.radialBlurStrength;
            float newFps = post.flickerFPS;
            float newDesat = post.desaturate;
            float newContrast = post.contrast;
            float newExposure = post.exposure;
            float newInvert = post.invertFlash;
            float newCoreBoost = post.coreFlashBoost;

            if (!newUseVol)
            {
                EditorGUILayout.Space(2);
                newRadWarp = EditorGUILayout.Slider("圆环/场景径向拉丝强度", post.radialWarpStrength, 0f, 0.25f);
                newBeamJag = EditorGUILayout.Slider("光束边缘锯齿扰动", post.beamEdgeJagged, 0f, 0.12f);
                newAngTile = EditorGUILayout.Slider("360° 锯齿密度(取整)", post.angularTiling, 1f, 12f);
                newRadTile = EditorGUILayout.Slider("径向拉丝拉伸密度", post.radialTiling, 0.2f, 12f);
                newSharp = EditorGUILayout.Slider("锯齿尖锐度", post.spikeSharpness, 0.5f, 4f);
                newPlanar = EditorGUILayout.Slider("横屏平面拉丝混合", post.planarDirectionalMix, 0f, 1f);
                newProtectR = EditorGUILayout.Slider("爆心保护半径", post.innerProtectRadius, 0f, 0.5f);
                newBlur = EditorGUILayout.Slider("外圈径向冲击模糊", post.radialBlurStrength, 0f, 0.15f);
                newFps = EditorGUILayout.Slider("作画抽帧频率 (Hz)", post.flickerFPS, 0f, 60f);
                EditorGUILayout.Space(2);
                newDesat = EditorGUILayout.Slider("冲击帧黑白去色度", post.desaturate, 0f, 1f);
                newContrast = EditorGUILayout.Slider("黑白高反差对比度", post.contrast, 0.5f, 3.5f);
                newExposure = EditorGUILayout.Slider("冲击帧曝光增益", post.exposure, 0.2f, 3f);
                newInvert = EditorGUILayout.Slider("黑白反色闪帧强度", post.invertFlash, 0f, 1f);
                newCoreBoost = EditorGUILayout.Slider("爆心白核过曝增亮", post.coreFlashBoost, 0f, 2f);
            }

            if (EditorGUI.EndChangeCheck())
            {
                Undo.RecordObject(ctrl, "Edit Impact Post Track");
                post.startTime = Mathf.Round(s * 100f) * 0.01f;
                post.endTime = Mathf.Round(end * 100f) * 0.01f;
                post.intensityCurve = newIntCurve;
                post.warpCurve = newWarpCurve;
                post.scratchTexture = newScratch;
                post.followControllerCenter = newFollow;
                post.useVolumeStyle = newUseVol;
                post.radialWarpStrength = newRadWarp;
                post.beamEdgeJagged = newBeamJag;
                post.angularTiling = newAngTile;
                post.radialTiling = newRadTile;
                post.spikeSharpness = newSharp;
                post.planarDirectionalMix = newPlanar;
                post.innerProtectRadius = newProtectR;
                post.radialBlurStrength = newBlur;
                post.flickerFPS = newFps;
                post.desaturate = newDesat;
                post.contrast = newContrast;
                post.exposure = newExposure;
                post.invertFlash = newInvert;
                post.coreFlashBoost = newCoreBoost;
                ctrl.previewInEditMode = true;
                ctrl.Evaluate(ctrl.currentTime);
                EditorUtility.SetDirty(ctrl);
                SceneView.RepaintAll();
                repaint?.Invoke();
            }
        }
    }

    private void DrawBlackHolePostDetail(BurstSequenceController ctrl, System.Action repaint)
    {
        var bh = ctrl.blackHolePost;
        if (bh == null) return;

        using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                Rect badge = GUILayoutUtility.GetRect(8f, 18f, GUILayout.Width(8f));
                if (Event.current.type == EventType.Repaint) EditorGUI.DrawRect(badge, new Color(0.98f, 0.68f, 0.28f));
                EditorGUILayout.LabelField("当前选中：★ 黑洞镜头冲击后处理 (模糊/色散 + 暗角/暖金曝光 + 微震/广角)", EditorStyles.boldLabel);
                GUILayout.FlexibleSpace();
                if (GUILayout.Button("对齐黑洞轨道", EditorStyles.miniButtonLeft, GUILayout.Width(82)))
                {
                    Undo.RecordObject(ctrl, "Align Black Hole Post Track");
                    if (ctrl.AlignBlackHolePostToVoidTrack())
                    {
                        ctrl.Evaluate(ctrl.currentTime);
                        EditorUtility.SetDirty(ctrl);
                        SceneView.RepaintAll();
                        repaint?.Invoke();
                    }
                }
                if (GUILayout.Button("套用撕裂预设", EditorStyles.miniButtonRight, GUILayout.Width(82)))
                {
                    Undo.RecordObject(ctrl, "Apply Black Hole Tear Preset");
                    bh.ApplyRadialTearPreset();
                    ctrl.Evaluate(ctrl.currentTime);
                    EditorUtility.SetDirty(ctrl);
                    SceneView.RepaintAll();
                    repaint?.Invoke();
                }
            }

            EditorGUILayout.HelpBox("自动复用已挂载的 BurstImpactRendererFeature（无需加新 Feature），窗口外零 Blit 开销；建议场景 Global Volume 同时开启 ACES Tonemapping + Bloom。", MessageType.None);

            EditorGUI.BeginChangeCheck();

            float s = bh.startTime;
            float end = bh.endTime;
            float sliderMax = Mathf.Max(ctrl.totalDuration, end, 0.2f);
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.PrefixLabel("起止时间 (s)");
                s = EditorGUILayout.FloatField(s, GUILayout.Width(48));
                EditorGUILayout.MinMaxSlider(ref s, ref end, 0f, sliderMax);
                end = EditorGUILayout.FloatField(end, GUILayout.Width(48));
            }
            s = Mathf.Clamp(s, 0f, Mathf.Max(0f, sliderMax - 0.03f));
            end = Mathf.Clamp(end, s + 0.03f, Mathf.Max(sliderMax, end));

            AnimationCurve newIntCurve = EditorGUILayout.CurveField("镜头总冲击曲线(白:模糊/色散/撕裂/暗角)", bh.intensityCurve, Color.white, new Rect(0f, 0f, 1f, 1.05f), GUILayout.Height(32));
            AnimationCurve newWarmCurve = EditorGUILayout.CurveField("曝光与暖金漫射曲线(金:白->璀璨金段抬起)", bh.warmSurgeCurve, new Color(1f, 0.76f, 0.28f), new Rect(0f, 0f, 1f, 1.05f), GUILayout.Height(32));

            bool newFollow = EditorGUILayout.ToggleLeft("自动追踪黑洞爆心屏幕坐标（Scene/Game 双视口同步）", bh.followControllerCenter);

            EditorGUILayout.Space(2);
            EditorGUILayout.LabelField("极速径向撕裂（零 atan2 / 零 pow / 零额外 Blit）", EditorStyles.miniBoldLabel);
            Texture2D newTearTex = (Texture2D)EditorGUILayout.ObjectField(
                new GUIContent("撕裂噪声贴图(留空自动复用冲击帧图)", "留空自动复用冲击帧贴图或 Feature 默认贴图；全空自动走极速纯 ALU 回退"),
                bh.tearScratchTexture, typeof(Texture2D), false);
            float newTearStr = EditorGUILayout.Slider("外圈径向撕裂强度", bh.radialTearStrength, 0f, 0.25f);
            float newTearAng = EditorGUILayout.Slider("360° 撕裂射线密度(取整)", bh.tearAngularTiling, 1f, 12f);
            float newTearSharp = EditorGUILayout.Slider("锯齿尖锐度(零pow纯乘法)", bh.tearSharpness, 0f, 1f);
            float newTearFps = EditorGUILayout.Slider("撕裂作画抽帧频率 (Hz)", bh.tearFlickerFPS, 0f, 60f);

            EditorGUILayout.Space(2);
            EditorGUILayout.LabelField("径向动态模糊 & 边缘 RGB 色散", EditorStyles.miniBoldLabel);
            float newBlur = EditorGUILayout.Slider("外圈径向速度模糊", bh.radialBlurStrength, 0f, 0.16f);
            float newChrom = EditorGUILayout.Slider("外圈边缘 RGB 色散", bh.chromaticSplit, 0f, 0.04f);
            float newProtR = EditorGUILayout.Slider("爆心清晰保护半径", bh.innerProtectRadius, 0f, 0.45f);
            float newProtSoft = EditorGUILayout.Slider("模糊/色散外扩过渡柔度", bh.innerProtectSoftness, 0.02f, 0.6f);

            EditorGUILayout.Space(2);
            EditorGUILayout.LabelField("动态暗角压迫 & 曝光/暖金环境漫射", EditorStyles.miniBoldLabel);
            float newVigStr = EditorGUILayout.Slider("四周暗角压迫强度", bh.vignetteStrength, 0f, 1f);
            float newVigStart = EditorGUILayout.Slider("暗角起始半径", bh.vignetteStart, 0.05f, 0.8f);
            float newVigSoft = EditorGUILayout.Slider("暗角羽化宽度", bh.vignetteSoftness, 0.05f, 1.0f);
            Color newVigCol = EditorGUILayout.ColorField("暗角深虚空底色", bh.vignetteColor);
            float newExpBoost = EditorGUILayout.Slider("金光段曝光冲击增益", bh.exposureBoost, 0f, 1.5f);
            float newWarmWash = EditorGUILayout.Slider("暖金大气环境漫射强度", bh.warmWashIntensity, 0f, 1.0f);
            float newCoreGlow = EditorGUILayout.Slider("爆心暖金溢光增益", bh.coreGlowBoost, 0f, 1.5f);
            Color newWarmCol = EditorGUILayout.ColorField("暖金大气漫射色", bh.warmWashColor);

            EditorGUILayout.Space(2);
            EditorGUILayout.LabelField("屏幕高频微震 & 二段式镜头广角脉冲", EditorStyles.miniBoldLabel);
            float newShakeAmp = EditorGUILayout.Slider("高频微震幅度", bh.shakeAmplitude, 0f, 0.04f);
            float newShakeFreq = EditorGUILayout.Slider("微震频率 (Hz)", bh.shakeFrequency, 10f, 120f);
            float newShakeDecay = EditorGUILayout.Slider("微震衰减速率(越大收得越干脆)", bh.shakeDecay, 1f, 15f);
            float newLensPunch = EditorGUILayout.Slider("镜头广角脉冲(初吸->爆推)", bh.lensPunchStrength, 0f, 0.40f);

            if (EditorGUI.EndChangeCheck())
            {
                Undo.RecordObject(ctrl, "Edit Black Hole Post Track");
                bh.startTime = Mathf.Round(s * 100f) * 0.01f;
                bh.endTime = Mathf.Round(end * 100f) * 0.01f;
                bh.intensityCurve = newIntCurve;
                bh.warmSurgeCurve = newWarmCurve;
                bh.followControllerCenter = newFollow;
                bh.tearScratchTexture = newTearTex;
                bh.radialTearStrength = newTearStr;
                bh.tearAngularTiling = newTearAng;
                bh.tearSharpness = newTearSharp;
                bh.tearFlickerFPS = newTearFps;
                bh.radialBlurStrength = newBlur;
                bh.chromaticSplit = newChrom;
                bh.innerProtectRadius = newProtR;
                bh.innerProtectSoftness = newProtSoft;
                bh.vignetteStrength = newVigStr;
                bh.vignetteStart = newVigStart;
                bh.vignetteSoftness = newVigSoft;
                bh.vignetteColor = newVigCol;
                bh.exposureBoost = newExpBoost;
                bh.warmWashIntensity = newWarmWash;
                bh.coreGlowBoost = newCoreGlow;
                bh.warmWashColor = newWarmCol;
                bh.shakeAmplitude = newShakeAmp;
                bh.shakeFrequency = newShakeFreq;
                bh.shakeDecay = newShakeDecay;
                bh.lensPunchStrength = newLensPunch;
                ctrl.previewInEditMode = true;
                ctrl.Evaluate(ctrl.currentTime);
                EditorUtility.SetDirty(ctrl);
                SceneView.RepaintAll();
                repaint?.Invoke();
            }
        }
    }

    private void DrawSpaceCollapsePostDetail(BurstSequenceController ctrl, System.Action repaint)
    {
        var sc = ctrl.spaceCollapsePost;
        if (sc == null) return;

        using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                Rect badge = GUILayoutUtility.GetRect(8f, 18f, GUILayout.Width(8f));
                if (Event.current.type == EventType.Repaint) EditorGUI.DrawRect(badge, new Color(0.48f, 0.85f, 1.0f));
                EditorGUILayout.LabelField("当前选中：★ 中心局部空间坍缩 (中心扭曲 + 向心拖影/色散 + 蓄力微颤)", EditorStyles.boldLabel);
                GUILayout.FlexibleSpace();
                if (GUILayout.Button("套用中心紧致预设", EditorStyles.miniButton, GUILayout.Width(104)))
                {
                    Undo.RecordObject(ctrl, "Apply Tight Center Collapse Preset");
                    sc.ApplyTightCenterPreset();
                    ctrl.Evaluate(ctrl.currentTime);
                    EditorUtility.SetDirty(ctrl);
                    SceneView.RepaintAll();
                    repaint?.Invoke();
                }
            }

            EditorGUILayout.HelpBox("几何扭曲（引力拉扯/微旋/波纹）在 BeforeRenderingTransparents 仅扭曲场景与天空盒，绝不折弯特效光束；光学层（向心拖影/局部色散/整屏微颤/气压暗角）在透明特效后叠加，让特效吃满拖影与不稳定质感。", MessageType.None);

            EditorGUI.BeginChangeCheck();

            float s = sc.startTime;
            float end = sc.endTime;
            float sliderMax = Mathf.Max(ctrl.totalDuration, end, 0.2f);
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.PrefixLabel("起止时间 (s)");
                s = EditorGUILayout.FloatField(s, GUILayout.Width(48));
                EditorGUILayout.MinMaxSlider(ref s, ref end, 0f, sliderMax);
                end = EditorGUILayout.FloatField(end, GUILayout.Width(48));
            }
            s = Mathf.Clamp(s, 0f, Mathf.Max(0f, sliderMax - 0.03f));
            end = Mathf.Clamp(end, s + 0.03f, Mathf.Max(sliderMax, end));

            AnimationCurve newIntCurve = EditorGUILayout.CurveField("空间坍缩强度曲线(蓄力渐强->临爆飙峰)", sc.intensityCurve, new Color(0.48f, 0.85f, 1.0f), new Rect(0f, 0f, 1f, 1.05f), GUILayout.Height(34));
            bool newFollow = EditorGUILayout.ToggleLeft("自动追踪坍缩奇点屏幕坐标（Scene/Game 双视口同步）", sc.followControllerCenter);

            EditorGUILayout.Space(2);
            EditorGUILayout.LabelField("中心局部引力坍缩（只锁核心周边）", EditorStyles.miniBoldLabel);
            float newPull = EditorGUILayout.Slider("中心引力坍缩强度", sc.pullStrength, 0f, 0.25f);
            float newRadius = EditorGUILayout.Slider("中心扭曲作用半径(越小越集中)", sc.collapseRadius, 0.08f, 0.85f);
            float newSwirl = EditorGUILayout.Slider("中心局部微旋弧度(负顺正逆)", sc.swirlStrength, -0.6f, 0.6f);

            EditorGUILayout.Space(2);
            EditorGUILayout.LabelField("向心径向拖影 & 局部空间不稳定色散", EditorStyles.miniBoldLabel);
            float newBlur = EditorGUILayout.Slider("向心径向拖影强度", sc.stretchBlurStrength, 0f, 0.12f);
            float newChrom = EditorGUILayout.Slider("局部空间色散强度", sc.chromaticSplit, 0f, 0.03f);
            float newInstab = EditorGUILayout.Slider("空间不稳定高频脉动", sc.instabilityFlicker, 0f, 1f);
            float newRipAmp = EditorGUILayout.Slider("中心引力波纹振幅", sc.rippleAmplitude, 0f, 0.03f);
            float newRipFreq = EditorGUILayout.Slider("引力波纹疏密频率", sc.rippleFrequency, 4f, 48f);
            float newRipSpeed = EditorGUILayout.Slider("引力波纹向心速度", sc.rippleSpeed, 0f, 30f);

            EditorGUILayout.Space(2);
            EditorGUILayout.LabelField("蓄力吸入递增相机颤抖 & 气压暗角", EditorStyles.miniBoldLabel);
            float newShakeAmp = EditorGUILayout.Slider("吸入相机微颤幅度", sc.shakeAmplitude, 0f, 0.025f);
            float newShakeFreq = EditorGUILayout.Slider("吸入微颤频率 (Hz)", sc.shakeFrequency, 15f, 120f);
            float newVig = EditorGUILayout.Slider("坍缩气压暗角压迫", sc.vignetteStrength, 0f, 0.9f);
            Color newVigCol = EditorGUILayout.ColorField("坍缩气压暗角底色", sc.vignetteTint);

            if (EditorGUI.EndChangeCheck())
            {
                Undo.RecordObject(ctrl, "Edit Space Collapse Post Track");
                sc.startTime = Mathf.Round(s * 100f) * 0.01f;
                sc.endTime = Mathf.Round(end * 100f) * 0.01f;
                sc.intensityCurve = newIntCurve;
                sc.followControllerCenter = newFollow;
                sc.pullStrength = newPull;
                sc.collapseRadius = newRadius;
                sc.swirlStrength = newSwirl;
                sc.rippleAmplitude = newRipAmp;
                sc.rippleFrequency = newRipFreq;
                sc.rippleSpeed = newRipSpeed;
                sc.stretchBlurStrength = newBlur;
                sc.chromaticSplit = newChrom;
                sc.instabilityFlicker = newInstab;
                sc.shakeAmplitude = newShakeAmp;
                sc.shakeFrequency = newShakeFreq;
                sc.vignetteStrength = newVig;
                sc.vignetteTint = newVigCol;
                ctrl.previewInEditMode = true;
                ctrl.Evaluate(ctrl.currentTime);
                EditorUtility.SetDirty(ctrl);
                SceneView.RepaintAll();
                repaint?.Invoke();
            }
        }
    }

    private void DrawCameraRecoilDetail(BurstSequenceController ctrl, System.Action repaint)
    {
        var cr = ctrl.cameraRecoil;
        if (cr == null) return;

        using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                Rect badge = GUILayoutUtility.GetRect(8f, 18f, GUILayout.Width(8f));
                if (Event.current.type == EventType.Repaint) EditorGUI.DrawRect(badge, new Color(0.30f, 0.95f, 0.74f));
                EditorGUILayout.LabelField("当前选中：★ 爆炸后 3D 相机震退冲击 (零 RT 开销)", EditorStyles.boldLabel);
                GUILayout.FlexibleSpace();
                if (GUILayout.Button("对齐黑洞轨道", EditorStyles.miniButtonLeft, GUILayout.Width(82)))
                {
                    Undo.RecordObject(ctrl, "Align Camera Recoil Track");
                    if (ctrl.AlignCameraRecoilToVoidTrack())
                    {
                        ctrl.Evaluate(ctrl.currentTime);
                        EditorUtility.SetDirty(ctrl);
                        SceneView.RepaintAll();
                        EditorApplication.QueuePlayerLoopUpdate();
                        repaint?.Invoke();
                    }
                }
                if (GUILayout.Button("震退回弹", EditorStyles.miniButtonMid, GUILayout.Width(60)))
                {
                    Undo.RecordObject(ctrl, "Camera Recoil Bounce Preset");
                    cr.ApplyBounceBackPreset();
                    ctrl.Evaluate(ctrl.currentTime);
                    EditorUtility.SetDirty(ctrl);
                    SceneView.RepaintAll();
                    EditorApplication.QueuePlayerLoopUpdate();
                    repaint?.Invoke();
                }
                if (GUILayout.Button("微漂刹停", EditorStyles.miniButtonRight, GUILayout.Width(60)))
                {
                    Undo.RecordObject(ctrl, "Camera Recoil Drift-Stop Preset");
                    cr.ApplyHoldBackPreset();
                    ctrl.Evaluate(ctrl.currentTime);
                    EditorUtility.SetDirty(ctrl);
                    SceneView.RepaintAll();
                    EditorApplication.QueuePlayerLoopUpdate();
                    repaint?.Invoke();
                }
            }

            EditorGUILayout.HelpBox("纯 CPU 3D 非线性增量运镜（零额外 RT 与显卡开销）：指数爆发急退 + FOV 错相呼吸回弹 + 临界阻尼微仰抬头（抖动统一归 ★ 黑洞镜头冲击 管）。仅驱动 Game 相机，保存/切 Play/编译/禁用时 100% 无损归位。", MessageType.None);

            EditorGUI.BeginChangeCheck();

            float s = cr.startTime;
            float end = cr.endTime;
            float sliderMax = Mathf.Max(ctrl.totalDuration, end, 0.2f);
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.PrefixLabel("起止时间 (s)");
                s = EditorGUILayout.FloatField(s, GUILayout.Width(48));
                EditorGUILayout.MinMaxSlider(ref s, ref end, 0f, sliderMax);
                end = EditorGUILayout.FloatField(end, GUILayout.Width(48));
            }
            s = Mathf.Clamp(s, 0f, Mathf.Max(0f, sliderMax - 0.03f));
            end = Mathf.Clamp(end, s + 0.03f, Mathf.Max(sliderMax, end));

            AnimationCurve newCurve = EditorGUILayout.CurveField("后退位移曲线(0=原位 -> 1=最大退距)", cr.recoilCurve, new Color(0.30f, 0.95f, 0.74f), new Rect(0f, 0f, 1f, 1.15f), GUILayout.Height(36));

            Camera newCam = (Camera)EditorGUILayout.ObjectField(
                new GUIContent("目标相机 (留空=MainCamera)", "指定要被震退的相机；留空自动查找场景 Main Camera"),
                cr.targetCamera, typeof(Camera), true);

            bool newEditPreview;
            bool newPushAway;
            using (new EditorGUILayout.HorizontalScope())
            {
                newEditPreview = EditorGUILayout.ToggleLeft("编辑模式实时预览", cr.previewInEditMode, GUILayout.Width(134));
                newPushAway = EditorGUILayout.ToggleLeft("沿爆心反方向震飞(取消=沿相机正后方)", cr.pushAwayFromCenter);
            }
            bool newHoldAtEnd = EditorGUILayout.ToggleLeft("窗口结束后保持退后位（直到循环归零或重置，适合震退刹停运镜）", cr.holdAtEnd);

            EditorGUILayout.Space(2);
            EditorGUILayout.LabelField("3D 物理震退 & 错相呼吸 / 抬头冲击", EditorStyles.miniBoldLabel);
            float newDist = EditorGUILayout.Slider("向后震退距离 (米)", cr.recoilDistance, 0f, 30f);
            float newMaxFov = EditorGUILayout.Slider("第一镜 FOV 上限 (°)",cr.maxFov,45f,120f);
            float newFov = EditorGUILayout.Slider("冲击广角张开 (FOV 度)", cr.fovKick, -15f, 35f);
            float newFovReturn = EditorGUILayout.Slider("广角提前回弹 (呼吸感)", cr.fovReturnDecay, 0f, 1f);
            float newPitch = EditorGUILayout.Slider("冲击微仰抬头 (Pitch 度)", cr.pitchKick, -8f, 8f);

            if (EditorGUI.EndChangeCheck())
            {
                Undo.RecordObject(ctrl, "Edit Camera Recoil Track");
                cr.startTime = Mathf.Round(s * 100f) * 0.01f;
                cr.endTime = Mathf.Round(end * 100f) * 0.01f;
                cr.recoilCurve = newCurve;
                cr.targetCamera = newCam;
                cr.previewInEditMode = newEditPreview;
                cr.pushAwayFromCenter = newPushAway;
                cr.holdAtEnd = newHoldAtEnd;
                cr.recoilDistance = newDist;
                cr.maxFov = newMaxFov;
                cr.fovKick = newFov;
                cr.fovReturnDecay = newFovReturn;
                cr.pitchKick = newPitch;
                ctrl.RefreshStage2Rain();
                ctrl.previewInEditMode = true;
                ctrl.Evaluate(ctrl.currentTime);
                EditorUtility.SetDirty(ctrl);
                SceneView.RepaintAll();
                EditorApplication.QueuePlayerLoopUpdate();
                repaint?.Invoke();
            }
        }
    }

    private void DrawMeteorEmergenceDetail(BurstSequenceController ctrl, System.Action repaint)
    {
        var me = ctrl.meteorEmergence;
        if (me == null) return;
        if (me.eyeOpenCurve == null) me.eyeOpenCurve = BurstSequenceController.MeteorEmergenceTrack.CreateDefaultEyeOpenCurve();
        if (me.glowColorBlendCurve == null) me.glowColorBlendCurve = BurstSequenceController.MeteorEmergenceTrack.CreateDefaultGlowColorCurve();
        if (me.diveProgressCurve == null) me.diveProgressCurve = BurstSequenceController.MeteorEmergenceTrack.CreateDefaultDiveCurve();
        if (me.scaleCurve == null) me.scaleCurve = BurstSequenceController.MeteorEmergenceTrack.CreateDefaultScaleCurve();

        using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                Rect badge = GUILayoutUtility.GetRect(8f, 18f, GUILayout.Width(8f));
                if (Event.current.type == EventType.Repaint) EditorGUI.DrawRect(badge, new Color(1.00f, 0.65f, 0.20f));
                EditorGUILayout.LabelField("当前选中：★ 云洞破开 & 陨石破云降临", EditorStyles.boldLabel);
                GUILayout.FlexibleSpace();
                if (GUILayout.Button("对齐爆炸", EditorStyles.miniButtonLeft, GUILayout.Width(60)))
                {
                    Undo.RecordObject(ctrl, "Align Meteor Track To Explosion");
                    ctrl.AlignMeteorTrackToExplosion();
                    ctrl.Evaluate(ctrl.currentTime);
                    EditorUtility.SetDirty(ctrl);
                    SceneView.RepaintAll();
                    EditorApplication.QueuePlayerLoopUpdate();
                    repaint?.Invoke();
                }
                if (GUILayout.Button("星铁破云预设", EditorStyles.miniButtonMid, GUILayout.Width(82)))
                {
                    Undo.RecordObject(ctrl, "Apply Star Rail Breach Preset");
                    me.ApplyStarRailBreachPreset(ctrl.stageCutTime);
                    if (ctrl.totalDuration < me.endTime) ctrl.totalDuration = me.endTime;
                    ctrl.Evaluate(ctrl.currentTime);
                    EditorUtility.SetDirty(ctrl);
                    SceneView.RepaintAll();
                    EditorApplication.QueuePlayerLoopUpdate();
                    repaint?.Invoke();
                }
                if (GUILayout.Button("一键挂陨石模型", EditorStyles.miniButtonRight, GUILayout.Width(96)))
                {
                    AttachMeteorRockToRoot(ctrl, repaint);
                }
            }

            EditorGUILayout.HelpBox("爆炸后动态炸开超级风暴涡眼并点燃炽热金白核光（非破坏性运行时覆盖，零污染渲染管线资产），同时驱动陨石沿当前主相机视线从云洞中央破云直冲镜头。", MessageType.None);

            EditorGUI.BeginChangeCheck();

            float s = me.startTime;
            float end = me.endTime;
            float sliderMax = Mathf.Max(ctrl.totalDuration, end, 0.2f);
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.PrefixLabel("起止时间 (s)");
                s = EditorGUILayout.FloatField(s, GUILayout.Width(48));
                EditorGUILayout.MinMaxSlider(ref s, ref end, 0f, sliderMax);
                end = EditorGUILayout.FloatField(end, GUILayout.Width(48));
            }
            s = Mathf.Clamp(s, 0f, Mathf.Max(0f, sliderMax - 0.05f));
            end = Mathf.Clamp(end, s + 0.05f, Mathf.Max(sliderMax, end));

            EditorGUILayout.Space(2);
            EditorGUILayout.LabelField("体积云洞动态破开 & 炽热爆亮联动", EditorStyles.miniBoldLabel);
            bool newLinkCloud = EditorGUILayout.ToggleLeft("联动超级风暴炸开云洞与核心金光", me.linkCloudEyeBreach);
            AnimationCurve newEyeOpenCurve = EditorGUILayout.CurveField("云洞破开曲线 (0=闭合 -> 1=全开)", me.eyeOpenCurve, new Color(1.00f, 0.68f, 0.22f), new Rect(0f, 0f, 1f, 1.1f), GUILayout.Height(34));
            float newEyeRadiusBoost = EditorGUILayout.Slider("涡眼半径扩张增量", me.eyeRadiusBoost, 0f, 0.35f);
            float newGlowAdd = EditorGUILayout.Slider("核心内发光增量", me.glowIntensityAdd, 0f, 60f);
            AnimationCurve newColorBlendCurve = EditorGUILayout.CurveField("金橙色温切换曲线", me.glowColorBlendCurve, new Color(1.00f, 0.85f, 0.42f), new Rect(0f, 0f, 1f, 1.1f), GUILayout.Height(30));
            Color newGlowCol = EditorGUILayout.ColorField(new GUIContent("云壁炽热发光色 (HDR)"), me.breachGlowColor, true, false, true);
            Color newCoreCol = EditorGUILayout.ColorField(new GUIContent("洞心白金核光色 (HDR)"), me.breachCoreColor, true, false, true);

            EditorGUILayout.Space(4);
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.HelpBox("YHSmoke 烟雾陨石（含激波罩 / 碎片 / 岩体）已独立至「★ YHSmoke 烟雾陨石」轨道，可单独拖动进入时刻（默认 1.55s）与俯冲参数。", MessageType.Info);
                if (GUILayout.Button("切到 YHSmoke 轨", GUILayout.Width(108), GUILayout.Height(36)))
                {
                    selectedTrack = YHSmokeTrackIndex;
                    repaint?.Invoke();
                }
            }

            bool newEditPreview = EditorGUILayout.ToggleLeft("编辑模式实时预览云洞破开", me.previewInEditMode);

            if (EditorGUI.EndChangeCheck())
            {
                Undo.RecordObject(ctrl, "Edit Meteor Emergence Track");
                me.startTime = Mathf.Round(s * 100f) * 0.01f;
                me.endTime = Mathf.Round(end * 100f) * 0.01f;
                me.linkCloudEyeBreach = newLinkCloud;
                me.eyeOpenCurve = newEyeOpenCurve;
                me.eyeRadiusBoost = newEyeRadiusBoost;
                me.glowIntensityAdd = newGlowAdd;
                me.glowColorBlendCurve = newColorBlendCurve;
                me.breachGlowColor = newGlowCol;
                me.breachCoreColor = newCoreCol;
                me.previewInEditMode = newEditPreview;
                ctrl.previewInEditMode = true;
                ctrl.Evaluate(ctrl.currentTime);
                EditorUtility.SetDirty(ctrl);
                SceneView.RepaintAll();
                EditorApplication.QueuePlayerLoopUpdate();
                repaint?.Invoke();
            }
        }
    }

    private void DrawYHSmokeDetail(BurstSequenceController ctrl, System.Action repaint)
    {
        var yh = ctrl.yhSmokeTrack;
        if (yh == null) return;
        if (yh.diveProgressCurve == null || yh.diveProgressCurve.length == 0)
        {
            yh.diveProgressCurve = BurstSequenceController.YHSmokeTrack.CreateDefaultDiveCurve();
        }
        if (yh.scaleCurve == null || yh.scaleCurve.length == 0)
        {
            yh.scaleCurve = BurstSequenceController.YHSmokeTrack.CreateDefaultScaleCurve();
        }

        Transform resolvedRoot = ctrl.ResolveYHSmokeRoot();

        using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                Rect badge = GUILayoutUtility.GetRect(8f, 18f, GUILayout.Width(8f));
                if (Event.current.type == EventType.Repaint) EditorGUI.DrawRect(badge, new Color(0.56f, 0.84f, 0.92f));
                EditorGUILayout.LabelField("当前选中：★ YHSmoke 烟雾陨石（顶中入场 → 3D 直线下坠覆盖）", EditorStyles.boldLabel);
                GUILayout.FlexibleSpace();

                if (GUILayout.Button("应用直线下落预设", EditorStyles.miniButtonLeft, GUILayout.Width(104)))
                {
                    Undo.RecordObject(ctrl, "Apply YHSmoke Straight Fall Preset");
                    yh.ResetToDefault(1.55f, Mathf.Max(4.87f, ctrl.meteorEmergence != null ? ctrl.meteorEmergence.endTime : 4.87f));
                    if (ctrl.totalDuration < yh.endTime) ctrl.totalDuration = yh.endTime;
                    ctrl.previewInEditMode = true;
                    ctrl.Evaluate(ctrl.currentTime);
                    EditorUtility.SetDirty(ctrl);
                    SceneView.RepaintAll();
                    EditorApplication.QueuePlayerLoopUpdate();
                    repaint?.Invoke();
                }

                if (GUILayout.Button("定位 YHSmoke", EditorStyles.miniButtonMid, GUILayout.Width(82)))
                {
                    if (resolvedRoot != null)
                    {
                        Selection.activeGameObject = resolvedRoot.gameObject;
                        EditorGUIUtility.PingObject(resolvedRoot.gameObject);
                    }
                    else
                    {
                        EditorUtility.DisplayDialog("未找到 YHSmoke", "场景中未找到名为 YHSmoke 的物体，请手动拖入下方「绑定 YHSmoke 总节点」。", "好");
                    }
                }

                if (GUILayout.Button("一键挂陨石模型", EditorStyles.miniButtonRight, GUILayout.Width(96)))
                {
                    AttachMeteorRockToRoot(ctrl, repaint);
                }
            }

            EditorGUILayout.HelpBox("默认 1.55s 从顶部正中 (0.49, 0.92) 出现，沿固定世界空间 3D 直线笔直坠向中下方 (0.50, 0.35) 并凭透视放大覆盖约 80% 视野（全程绝不拐弯）。", MessageType.None);

            EditorGUI.BeginChangeCheck();

            Transform newTargetRoot = (Transform)EditorGUILayout.ObjectField("绑定 YHSmoke 总节点（留空自动查找）", yh.targetRoot, typeof(Transform), true);
            Transform newRockVisual = (Transform)EditorGUILayout.ObjectField("陨石岩体子物体（自转，留空自动查找）", yh.rockVisual, typeof(Transform), true);

            float s = yh.startTime;
            float end = yh.endTime;
            float sliderMax = Mathf.Max(ctrl.totalDuration, end, 0.2f);
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.PrefixLabel("起止时间 (s)");
                s = EditorGUILayout.FloatField(s, GUILayout.Width(48));
                EditorGUILayout.MinMaxSlider(ref s, ref end, 0f, sliderMax);
                end = EditorGUILayout.FloatField(end, GUILayout.Width(48));
            }
            s = Mathf.Clamp(s, 0f, Mathf.Max(0f, sliderMax - 0.05f));
            end = Mathf.Clamp(end, s + 0.05f, Mathf.Max(sliderMax, end));

            EditorGUILayout.Space(2);
            EditorGUILayout.LabelField("画面位置与大小控制", EditorStyles.miniBoldLabel);
            float newOverallScale = EditorGUILayout.Slider("整体大小倍率", yh.overallScale, 0.05f, 12f);
            float templateScale = EditorGUILayout.Slider(new GUIContent("陨石模板基础缩放","场景根节点 YHSmoke 和从它生成的陨石共用，不叠加预览缩放。"),yh.templateScale,0.05f,4f);

            bool newEditPreview;
            bool newHideOutside;
            using (new EditorGUILayout.HorizontalScope())
            {
                newEditPreview = EditorGUILayout.ToggleLeft("编辑模式实时预览", yh.previewInEditMode, GUILayout.Width(134));
                newHideOutside = EditorGUILayout.ToggleLeft("区间外自动隐藏 YHSmoke", yh.hideOutsideWindow);
            }

            bool newSimParticles;
            bool newHideFallUI;
            using (new EditorGUILayout.HorizontalScope())
            {
                newSimParticles = EditorGUILayout.ToggleLeft("编辑模式模拟烟雾粒子", yh.simulateParticlesInEditMode, GUILayout.Width(154));
                newHideFallUI = EditorGUILayout.ToggleLeft("隐藏左上角「烟雾下落」UI (按H可切换)", yh.hideSmokeFallUI);
            }

            EditorGUILayout.Space(2);
            bool newDrivePlunge = EditorGUILayout.ToggleLeft("驱动破云俯冲轨迹（取消则保留 YHSmoke 场景原位，仅控显隐、大小与粒子）", yh.drivePlungeTrajectory);

            bool newUseViewport = yh.useScreenViewportAnchor;
            Vector2 newStartVp = yh.startViewport;
            Vector2 newEndVpDelta = yh.endViewportDelta;
            bool newFollowCam = yh.followMainCameraAxis;
            bool newAlignFwd = yh.alignMeteorForward;
            float newSpawnDist = yh.spawnDistance;
            float newEndDist = yh.endDistance;
            Vector2 newLateral = yh.lateralOffset;
            AnimationCurve newDiveCurve = yh.diveProgressCurve;
            AnimationCurve newScaleCurve = yh.scaleCurve;

            using (new EditorGUI.DisabledScope(!newDrivePlunge))
            {
                newUseViewport = EditorGUILayout.ToggleLeft("按屏幕视口路径下坠（0~1 精准控制起点与覆盖终点）", yh.useScreenViewportAnchor);
                using (new EditorGUI.DisabledScope(!newUseViewport))
                {
                    float startX = EditorGUILayout.Slider("起点水平位置 X (0左 → 1右)", yh.startViewport.x, 0f, 1f);
                    float startY = EditorGUILayout.Slider("起点垂直位置 Y (0下 → 1上)", yh.startViewport.y, 0f, 1f);
                    Vector2 curEndVp = yh.startViewport + yh.endViewportDelta;
                    float endX = EditorGUILayout.Slider("终点水平位置 X (0左 → 1右)", curEndVp.x, 0f, 1f);
                    float endY = EditorGUILayout.Slider("终点垂直位置 Y (0下 → 1上)", curEndVp.y, 0f, 1f);
                    newStartVp = new Vector2(startX, startY);
                    newEndVpDelta = new Vector2(endX - startX, endY - startY);
                }

                EditorGUILayout.Space(2);
                using (new EditorGUILayout.HorizontalScope())
                {
                    newFollowCam = EditorGUILayout.ToggleLeft("沿主相机仰视视线冲锋", yh.followMainCameraAxis, GUILayout.Width(160));
                    newAlignFwd = EditorGUILayout.ToggleLeft("自动对齐激波鼻尖(-Z)", yh.alignMeteorForward);
                }

                newSpawnDist = EditorGUILayout.Slider("起点距离 (米)", yh.spawnDistance, 20f, 240f);
                newEndDist = EditorGUILayout.Slider("终点距离 (米)", yh.endDistance, 5f, 80f);
                newLateral = EditorGUILayout.Vector2Field("额外米级横纵微调 (X左右 / Y上下)", yh.lateralOffset);
                newDiveCurve = EditorGUILayout.CurveField("破云冲锋位移曲线 (0=起点 -> 1=终点)", yh.diveProgressCurve, new Color(1.00f, 0.72f, 0.36f), new Rect(0f, 0f, 1f, 1.1f), GUILayout.Height(34));
                newScaleCurve = EditorGUILayout.CurveField("时间缩放曲线 (乘以整体大小倍率)", yh.scaleCurve, new Color(0.56f, 0.84f, 0.92f), new Rect(0f, 0f, 1f, 1.8f), GUILayout.Height(30));
            }

            Vector3 newSpin = EditorGUILayout.Vector3Field("岩体翻滚角速度 (度/秒)", yh.rockSpinSpeed);

            if (EditorGUI.EndChangeCheck())
            {
                Undo.RecordObject(ctrl, "Edit YHSmoke Track");
                yh.targetRoot = newTargetRoot;
                yh.rockVisual = newRockVisual;
                yh.startTime = Mathf.Round(s * 100f) * 0.01f;
                yh.endTime = Mathf.Round(end * 100f) * 0.01f;
                yh.overallScale = newOverallScale;
                if (yh.templateScale != templateScale)
                {
                    yh.templateScale = templateScale;
                    ctrl.RebuildMeteorSwarmPool();
                }
                yh.previewInEditMode = newEditPreview;
                yh.hideOutsideWindow = newHideOutside;
                yh.simulateParticlesInEditMode = newSimParticles;
                yh.hideSmokeFallUI = newHideFallUI;
                if (Application.isPlaying)
                {
                    YHSmokeFallUI.SetGlobalVisible(!newHideFallUI);
                }
                yh.drivePlungeTrajectory = newDrivePlunge;
                yh.useScreenViewportAnchor = newUseViewport;
                yh.startViewport = newStartVp;
                yh.endViewportDelta = newEndVpDelta;
                yh.followMainCameraAxis = newFollowCam;
                yh.alignMeteorForward = newAlignFwd;
                yh.spawnDistance = newSpawnDist;
                yh.endDistance = newEndDist;
                yh.lateralOffset = newLateral;
                yh.diveProgressCurve = newDiveCurve;
                yh.scaleCurve = newScaleCurve;
                yh.rockSpinSpeed = newSpin;
                ctrl.previewInEditMode = true;
                ctrl.Evaluate(ctrl.currentTime);
                EditorUtility.SetDirty(ctrl);
                SceneView.RepaintAll();
                EditorApplication.QueuePlayerLoopUpdate();
                repaint?.Invoke();
            }

            if (resolvedRoot == null)
            {
                EditorGUILayout.HelpBox("当前未在场景中找到 YHSmoke，请确认 Hierarchy 中存在 YHSmoke 或手动拖入上方槽位。", MessageType.Warning);
            }
        }
    }

    private bool showRainNear = true, showRainMid, showRainFar, showRainFragments = true;
    private bool showRainMotion, showRainSmoke;
    private bool showBurstDome, showBurstFlow, showBurstRing, showBurstFlash;
    private bool showBurstCrater, showBurstWave;
    private bool showBurstViolet = true;

    private void DrawBurstViolet(ref BurstSequenceController.Stage2ImpactSettings impact)
    {
        showBurstViolet = EditorGUILayout.Foldout(showBurstViolet,"电离紫光（触地即亮）",true);
        if (!showBurstViolet) return;
        using (new EditorGUI.IndentLevelScope())
        {
            ref var shape = ref impact.burstStyle.violetShape;
            ref var timing = ref impact.burstStyle.violetTiming;
            impact.burstViolet = EditorGUILayout.Slider("径向电离紫光强度",impact.burstViolet,0f,2.5f);
            shape.x = EditorGUILayout.Slider("起始半径倍率",shape.x,0.1f,1.6f);
            shape.y = EditorGUILayout.Slider("径向拉伸范围（追加倍率）",shape.y,0f,1.4f);
            shape.z = EditorGUILayout.Slider("横向宽度倍率",shape.z,0.2f,1.8f);
            shape.w = EditorGUILayout.Slider("纵向高度倍率",shape.w,0.2f,1.8f);
            timing.x = EditorGUILayout.Slider("扩张结束（进度）",timing.x,0.01f,1f);
            timing.y = EditorGUILayout.Slider("淡出开始（进度）",timing.y,0f,timing.z - 0.01f);
            timing.z = EditorGUILayout.Slider("淡出结束（进度）",timing.z,timing.y + 0.01f,1f);
            if (GUILayout.Button("仅重置紫光"))
            {
                var defaults = BurstSequenceController.Stage2ImpactSettings.Default;
                impact.burstViolet = defaults.burstViolet;
                shape = defaults.burstStyle.violetShape;
                timing = defaults.burstStyle.violetTiming;
            }
        }
    }

    private void DrawBurstStyle(ref BurstSequenceController.ImpactBurstStyle style)
    {
        showBurstWave = EditorGUILayout.Foldout(showBurstWave,"爆炸波调色",true);
        if (showBurstWave)
        {
            ref var wave = ref style.wave;
            wave.brightness = EditorGUILayout.Slider("波体亮度倍率",wave.brightness,0f,2f);
            wave.rimBrightness = EditorGUILayout.Slider("边缘高光倍率",wave.rimBrightness,0f,2f);
            wave.coolStart = EditorGUILayout.Slider("转色开始（进度）",wave.coolStart,0f,0.99f);
            wave.coolEnd = EditorGUILayout.Slider("转色结束（进度）",wave.coolEnd,wave.coolStart + 0.01f,1f);
            wave.waveStart = EditorGUILayout.ColorField(new GUIContent("初爆色（HDR）"),wave.waveStart,true,false,true);
            wave.waveMiddle = EditorGUILayout.ColorField(new GUIContent("中段色（HDR）"),wave.waveMiddle,true,false,true);
            wave.waveEnd = EditorGUILayout.ColorField(new GUIContent("消散色（HDR）"),wave.waveEnd,true,false,true);
            wave.waveCore = EditorGUILayout.ColorField(new GUIContent("贴地核心色（HDR）"),wave.waveCore,true,false,true);
            wave.waveSpot = EditorGUILayout.ColorField(new GUIContent("火焰斑块色（HDR）"),wave.waveSpot,true,false,true);
            wave.waveRimStart = EditorGUILayout.ColorField(new GUIContent("初爆边缘色（HDR）"),wave.waveRimStart,true,false,true);
            wave.waveRimEnd = EditorGUILayout.ColorField(new GUIContent("消散边缘色（HDR）"),wave.waveRimEnd,true,false,true);
            if (GUILayout.Button("仅重置爆炸波调色")) wave = BurstSequenceController.ImpactWaveStyle.Default;
        }
        showBurstDome = EditorGUILayout.Foldout(showBurstDome,"双层穹顶",true);
        if (showBurstDome)
        {
            style.domeHeight = EditorGUILayout.Slider("穹顶高宽比",style.domeHeight,0.2f,1.5f);
            style.domeOpacity = EditorGUILayout.Slider("核心不透明度",style.domeOpacity,0f,1f);
            style.shellRadius = EditorGUILayout.Slider("外壳半径倍率",style.shellRadius,1f,2f);
            style.shellBrightness = EditorGUILayout.Slider("外壳亮度",style.shellBrightness,0f,4f);
        }
        showBurstFlow = EditorGUILayout.Foldout(showBurstFlow,"噪声与拉丝",true);
        if (showBurstFlow)
        {
            style.warp = EditorGUILayout.Slider("纹理扭曲",style.warp,0f,3f);
            style.streak = EditorGUILayout.Slider("拉丝强度",style.streak,0f,3f);
            style.scroll = EditorGUILayout.Slider("上冲速度倍率",style.scroll,0f,4f);
            style.dissolve = EditorGUILayout.Slider("溶解起点（进度）",style.dissolve,0f,0.75f);
        }
        showBurstRing = EditorGUILayout.Foldout(showBurstRing,"地面冲击环",true);
        if (showBurstRing)
        {
            style.ringRadius = EditorGUILayout.Slider("地浪半径倍率",style.ringRadius,0.5f,4f);
            style.ringWidth = EditorGUILayout.Slider("内侧拖尾宽度",style.ringWidth,0.03f,0.9f);
            style.ringBrightness = EditorGUILayout.Slider("地浪亮度",style.ringBrightness,0f,4f);
            style.ringWarp = EditorGUILayout.Slider("环形扰动",style.ringWarp,0f,2f);
        }
        showBurstCrater = EditorGUILayout.Foldout(showBurstCrater,"地面裂坑",true);
        if (showBurstCrater)
        {
            style.craterRadius = EditorGUILayout.Slider("裂坑半径倍率（0 关闭）",style.craterRadius,0f,4f);
            style.craterDuration = EditorGUILayout.Slider("裂坑留存时长（秒）",style.craterDuration,0.2f,5f);
            style.craterDarkness = EditorGUILayout.Slider("坑底暗度",style.craterDarkness,0f,1f);
            style.craterGlow = EditorGUILayout.Slider("裂缝熔岩亮度",style.craterGlow,0f,4f);
            style.ridgeScale = EditorGUILayout.Slider("碎石突起大小",style.ridgeScale,0f,3f);
            style.ridgeRadius = EditorGUILayout.Slider("碎石围圈范围",style.ridgeRadius,0.3f,1.6f);
            style.ridgeTilt = EditorGUILayout.Slider("碎石掀翻角度",style.ridgeTilt,0.2f,1.8f);
            style.ridgeGlow = EditorGUILayout.Slider("碎石熔岩烤亮",style.ridgeGlow,0f,4f);
            style.ridgeHeight = EditorGUILayout.Slider("碎石翘起高度",style.ridgeHeight,0.2f,1.6f);
            style.ridgeSpread = EditorGUILayout.Slider("外围裂带范围",style.ridgeSpread,2f,4f);
            style.groundCrackWidth = EditorGUILayout.Slider("前景地裂宽度（0 关闭）",style.groundCrackWidth,0f,2f);
            style.groundLavaGlow = EditorGUILayout.Slider("前景熔岩亮度",style.groundLavaGlow,0f,4f);
        }
        showBurstFlash = EditorGUILayout.Foldout(showBurstFlash,"爆闪与火花",true);
        if (showBurstFlash)
        {
            style.flashTime = EditorGUILayout.Slider("瞬闪时长（秒）",style.flashTime,0.02f,0.4f);
            style.flashStrength = EditorGUILayout.Slider("中心亮度",style.flashStrength,0f,4f);
            style.flare = EditorGUILayout.Slider("横向眩光强度",style.flare,0f,4f);
            style.spark = EditorGUILayout.Slider("火花亮度",style.spark,0f,4f);
        }
        if (GUILayout.Button("仅重置爆炸细节")) style = BurstSequenceController.ImpactBurstStyle.Default;
    }

    private static void DrawCloseFace(string label,ref BurstSequenceController.CloseFaceSettings face)
    {
        using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.LabelField(label,EditorStyles.boldLabel);
                if (GUILayout.Button("重置本颗",GUILayout.Width(76f)))
                {
                    face = BurstSequenceController.CloseFaceSettings.Default;
                    GUI.changed = true;
                }
            }
            face.forwardOffset = EditorGUILayout.Slider("前后偏移（米，正值更远）",face.forwardOffset,-15f,25f);
            face.sideOffset = EditorGUILayout.Slider("左右偏移（米，正值向右）",face.sideOffset,-20f,20f);
            face.radiusScale = EditorGUILayout.Slider("额外半径倍率",face.radiusScale,0.25f,3f);
            face.glow = EditorGUILayout.Slider("贴脸辉光强度",face.glow,0f,3f);
            face.triggerRatio = EditorGUILayout.Slider(new GUIContent("吞没起点","球半径与镜头距离的比值，越大越晚开始。"),face.triggerRatio,0.1f,1.1f);
            face.fadeStart = EditorGUILayout.Slider("开始退光（爆炸进度 %）",face.fadeStart * 100f,5f,65f) * 0.01f;
        }
    }

    private void DrawRainImpact(ref BurstSequenceController.Stage2ImpactSettings impact,ref Transform ground,ref Texture2D burstNoise,ref Texture2D shapes,ref Texture2D domeFire,BurstSequenceController.Stage2RainSettings rain)
    {
        impact.nearCount = Mathf.Clamp(impact.nearCount,0,rain.near.count);
        impact.midCount = Mathf.Clamp(impact.midCount,0,rain.mid.count);
        using (new EditorGUI.IndentLevelScope())
        {
            ground = (Transform)EditorGUILayout.ObjectField("落地平面（默认 Plane）",ground,typeof(Transform),true);
            impact.nearCount = EditorGUILayout.IntSlider("近景砸地数量",impact.nearCount,0,rain.near.count);
            impact.midCount = EditorGUILayout.IntSlider("中景砸地数量",impact.midCount,0,rain.mid.count);
            impact.midDistanceRange = RainRange("中景砸地距离（米）",impact.midDistanceRange,20f,450f);
            impact.midDistanceRange.x = Mathf.Min(impact.midDistanceRange.x,440f);
            impact.midDistanceRange.y = Mathf.Max(impact.midDistanceRange.y,impact.midDistanceRange.x + 10f);
            impact.midFarScale = EditorGUILayout.Slider("远景砸地倍率",impact.midFarScale,1f,4f);
            impact.startOffset = Mathf.Max(0f,EditorGUILayout.FloatField("开始偏移（秒）",impact.startOffset));
            impact.midImpactLead = Mathf.Max(0f,EditorGUILayout.FloatField(new GUIContent("中景先炸时间（秒）","中景首颗比近景提前下落并触地。最早从第二境开始，提前空间不足时顺延近景。0 保持原排期。"),impact.midImpactLead));
            impact.spawnDuration = Mathf.Max(0f,EditorGUILayout.FloatField("砸地发车总时长（秒，0 到片尾）",impact.spawnDuration));
            impact.fallDurationRange = RainRange("单颗下落时长（秒，快 / 慢）",impact.fallDurationRange,0.05f,5f);
            impact.nearDistanceRatio = EditorGUILayout.Slider("近景砸地距离倍率",impact.nearDistanceRatio,0.05f,1.5f);
            impact.trailFadeHold = EditorGUILayout.Slider("撞地留尾时长（秒）",impact.trailFadeHold,0f,6f);
            impact.trailLifeRatio = EditorGUILayout.Slider("砸地拖尾寿命倍率",impact.trailLifeRatio,0.25f,2f);
            impact.trailFireScale = EditorGUILayout.Slider("砸地火光衰减倍率",impact.trailFireScale,1f,6f);
            impact.trailWidthScale = EditorGUILayout.Slider("砸地拖尾宽度倍率",impact.trailWidthScale,0.15f,1.2f);
            impact.burstEnabled = EditorGUILayout.Toggle("落地爆炸",impact.burstEnabled);
            if (impact.burstEnabled)
            {
                burstNoise = (Texture2D)EditorGUILayout.ObjectField("爆炸噪声图（R扭曲 G拉丝 B溶解）",burstNoise,typeof(Texture2D),false);
                shapes = (Texture2D)EditorGUILayout.ObjectField(new GUIContent("爆炸形状（RGBA）","R 冲击环，G 电离紫光，B 火舌，A 横向爆闪"),shapes,typeof(Texture2D),false);
                domeFire = (Texture2D)EditorGUILayout.ObjectField("穹顶火焰斑块",domeFire,typeof(Texture2D),false);
                impact.burstRadius = EditorGUILayout.Slider("爆炸半径（米）",impact.burstRadius,1f,60f);
                impact.closeFaceBurstCount = EditorGUILayout.IntSlider("贴脸爆炸数量",impact.closeFaceBurstCount,0,4);
                using (new EditorGUI.DisabledScope(impact.closeFaceBurstCount == 0 || impact.nearCount == 0))
                {
                    impact.closeFaceDistance = EditorGUILayout.Slider("贴脸前向距离（米）",impact.closeFaceDistance,2.5f,25f);
                    impact.closeFaceRadiusScale = EditorGUILayout.Slider("贴脸半径倍率",impact.closeFaceRadiusScale,1f,3.5f);
                }
                int activeFaces = Mathf.Min(impact.closeFaceBurstCount,impact.nearCount);
                if (activeFaces >= 2) DrawCloseFace("强贴脸 · 倒数第二颗",ref impact.penultimateFace);
                if (activeFaces >= 1) DrawCloseFace("强贴脸 · 最后一颗",ref impact.lastFace);
                impact.burstDuration = EditorGUILayout.Slider("爆炸时长（秒）",impact.burstDuration,0.15f,2f);
                impact.burstBrightness = EditorGUILayout.Slider("爆炸总亮度",impact.burstBrightness,0f,4f);
                impact.burstDebris = EditorGUILayout.Slider("碎石大小",impact.burstDebris,0f,2.5f);
                DrawBurstViolet(ref impact);
                impact.burstFireEnabled = EditorGUILayout.Toggle("炸开复用主陨石溅火",impact.burstFireEnabled);
                if (impact.burstFireEnabled)
                {
                    impact.burstFireScale = EditorGUILayout.Slider("溅火大小倍率",impact.burstFireScale,0.1f,3f);
                    impact.burstFireCount = EditorGUILayout.IntSlider("近景溅火团数",impact.burstFireCount,1,14);
                    EditorGUILayout.LabelField($"中景每颗 {(impact.burstFireCount + 1) / 2} 团，全场最多同时显示 180 团。",EditorStyles.miniLabel);
                }
                DrawBurstStyle(ref impact.burstStyle);
            }
        }
    }

    private static Vector2 RainRange(string label,Vector2 value,float min,float max)
    {
        value = EditorGUILayout.Vector2Field(label,value);
        value.x = Mathf.Clamp(value.x,min,max);
        value.y = Mathf.Clamp(value.y,value.x,max);
        return value;
    }

    private static void DrawRainLayer(string label,ref bool expanded,ref BurstSequenceController.RainLayer layer,int limit)
    {
        expanded = EditorGUILayout.Foldout(expanded,$"{label}  ·  {layer.count} 颗",true);
        if (!expanded) return;
        using (new EditorGUI.IndentLevelScope())
        {
            layer.count = EditorGUILayout.IntSlider("数量（0 关闭）",layer.count,0,limit);
            layer.depth = RainRange("投影深度（米，近 / 远）",layer.depth,10f,950f);
            layer.top = EditorGUILayout.Slider("切镜高度",layer.top,0.15f,1.4f);
            layer.bottom = EditorGUILayout.Slider("结束高度",layer.bottom,-0.2f,layer.top - 0.12f);
            layer.scale = EditorGUILayout.Slider("整体大小",layer.scale,0.05f,2.5f);
            layer.radius = EditorGUILayout.Slider("激波半径",layer.radius,0.5f,8f);
            layer.stretch = EditorGUILayout.Slider("纵向拉伸",layer.stretch,0.25f,8f);
        }
    }

    private void DrawStage2Impact(BurstSequenceController ctrl,System.Action repaint)
    {
        var track = ctrl.Stage2Rain;
        var impact = track.impact;
        Transform ground = track.impactGround;
        Texture2D burstNoise = track.impactBurstNoise, shapes = track.impactBurstShapes, domeFire = track.impactBurstDomeFire;
        ctrl.GetStage2ImpactRange(out float start,out float end);
        using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
        {
            EditorGUI.BeginChangeCheck();
            impact.enabled = EditorGUILayout.ToggleLeft($"第二镜陨石砸地 · {track.ImpactCount} 颗",impact.enabled,EditorStyles.boldLabel);
            bool preview = EditorGUILayout.ToggleLeft("编辑模式预览砸地",track.impactPreview);
            bool simulate = EditorGUILayout.ToggleLeft("预览砸地烟尾和溅火",track.impactSimulate);
            start = Mathf.Clamp(EditorGUILayout.DelayedFloatField("开始时间（秒）",start),0f,ctrl.totalDuration - 0.03f);
            end = Mathf.Clamp(EditorGUILayout.DelayedFloatField("结束时间（秒）",end),start + 0.03f,ctrl.totalDuration);
            if (GUILayout.Button("对齐陨石雨时间（仅本次）"))
            {
                ctrl.GetStage2RainRange(out start,out end);
                GUI.changed = true;
            }
            EditorGUILayout.LabelField("数量从近、中景总数中分配。片段结束时隐藏爆炸和裂坑。",EditorStyles.miniLabel);
            DrawRainImpact(ref impact,ref ground,ref burstNoise,ref shapes,ref domeFire,track.settings);
            if (GUILayout.Button("恢复砸地参数默认值"))
            {
                impact = BurstSequenceController.Stage2ImpactSettings.Default;
                GUI.changed = true;
            }
            if (!EditorGUI.EndChangeCheck()) return;
            bool sameTextures = burstNoise == track.impactBurstNoise && shapes == track.impactBurstShapes && domeFire == track.impactBurstDomeFire;
            if (start == track.impactStartTime && end == track.impactEndTime && preview == track.impactPreview && simulate == track.impactSimulate &&
                ground == track.impactGround && sameTextures && impact.Equals(track.impact)) return;
            Undo.RecordObject(ctrl,"调整第二镜陨石砸地");
            track.impactStartTime = start;
            track.impactEndTime = end;
            track.impactPreview = preview;
            track.impactSimulate = simulate;
            track.impactGround = ground;
            track.impactBurstNoise = burstNoise;
            track.impactBurstShapes = shapes;
            track.impactBurstDomeFire = domeFire;
            track.EnsureImpactBurstNoise();
            track.impact = impact;
            ctrl.RefreshStage2Rain();
            ctrl.previewInEditMode = true;
            ctrl.Evaluate(ctrl.currentTime);
            EditorUtility.SetDirty(ctrl);
            SceneView.RepaintAll();
            EditorApplication.QueuePlayerLoopUpdate();
            repaint?.Invoke();
        }
    }

    private void DrawStage2Rain(BurstSequenceController ctrl,System.Action repaint)
    {
        var track = ctrl.Stage2Rain;
        var rain = track.settings;
            float masterBrightness = track.masterBrightness;
        ctrl.GetStage2RainRange(out float rainStart,out float rainEnd);
        bool customTiming = track.customTiming, timingChanged = false;
        Transform smoke = track.rainSmokeSource, template = track.templateOverride;
        bool preview = track.previewInEditMode, simulate = track.simulateParticlesInEditMode;
        using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
        {
            EditorGUI.BeginChangeCheck();
            bool enabled = EditorGUILayout.ToggleLeft($"第二镜陨石雨 · 背景 {track.Total - track.ImpactCount} 颗（含砸地共 {track.Total} 颗）",track.enabled,EditorStyles.boldLabel);
            if (enabled)
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button("预览切镜首帧") && ctrl.cameraCutPullback != null)
                    {
                        Undo.RecordObject(ctrl,"预览第二镜陨石雨");
                        ctrl.previewInEditMode = track.previewInEditMode = preview = true;
                        ctrl.currentTime = Mathf.Clamp(ctrl.cameraCutPullback.startTime,0f,ctrl.totalDuration);
                        ctrl.Evaluate(ctrl.currentTime);
                        SceneView.RepaintAll();
                        repaint?.Invoke();
                    }
                    if (GUILayout.Button("恢复陨石雨默认值"))
                    {
                        rain = BurstSequenceController.Stage2RainSettings.Default;
                        masterBrightness = 1f;
                        GUI.changed = true;
                    }
                }
                if (ctrl.cameraCutPullback == null || !ctrl.cameraCutPullback.enabled)
                    EditorGUILayout.HelpBox("启用相机切镜后才能预览第二镜陨石雨。",MessageType.Info);
                EditorGUI.BeginChangeCheck();
                rainStart = Mathf.Clamp(EditorGUILayout.DelayedFloatField("开始时间（秒）",rainStart),0f,ctrl.totalDuration - 0.03f);
                rainEnd = Mathf.Clamp(EditorGUILayout.DelayedFloatField("结束时间（秒）",rainEnd),rainStart + 0.03f,ctrl.totalDuration);
                timingChanged = EditorGUI.EndChangeCheck();
                if (timingChanged) customTiming = true;
                if (!customTiming) EditorGUILayout.LabelField("跟随切镜至序列结束，拖动或输入时间后独立计时。",EditorStyles.miniLabel);
                else if (GUILayout.Button("恢复跟随切镜至序列结束"))
                {
                    customTiming = false;
                    timingChanged = true;
                    GUI.changed = true;
                }
                template = (Transform)EditorGUILayout.ObjectField("第二镜模板（默认 YHSmoke）",template,typeof(Transform),true);
                preview = EditorGUILayout.ToggleLeft("编辑模式预览第二镜陨石雨",preview);
                simulate = EditorGUILayout.ToggleLeft("预览烟尾和次生粒子",simulate);
                rain.halfWidth = EditorGUILayout.Slider("水平覆盖宽度（%）",rain.halfWidth * 200f,20f,180f) / 200f;
                rain.scatter = EditorGUILayout.Slider("疏密与节奏变化",rain.scatter,0f,1f);
                rain.fireDuration = EditorGUILayout.Slider("红色拖尾时长倍率",rain.fireDuration,0.5f,2.5f);
                rain.maxTilt = EditorGUILayout.Slider("最大外倾角（°）",rain.maxTilt,0f,65f);
                masterBrightness = EditorGUILayout.Slider("陨石雨亮度总系数",masterBrightness,0f,5f);
                rain.brightness = EditorGUILayout.Slider("激波亮度倍率",rain.brightness,0.1f,2.5f);
                rain.farTintBrightness = EditorGUILayout.Slider("远景空气透视亮度",rain.farTintBrightness,0.1f,2.5f);
                rain.rainWidthScale = EditorGUILayout.Slider(new GUIContent("中远景细度倍率","数值越小越细，仅影响非落地中景和远景。"),rain.rainWidthScale,0.25f,2f);
                rain.foregroundScale = EditorGUILayout.Slider("近景距离倍率",rain.foregroundScale,0.05f,1f);
                EditorGUILayout.HelpBox("高度从屏幕底部 0 到顶部 1。近景距离和尺寸同步缩放。数量设为 0 可单独隐藏该层。",MessageType.None);
                DrawRainLayer("近景 · LOD0",ref showRainNear,ref rain.near,40);
                if (showRainNear && rain.near.count > 0)
                {
                    using (new EditorGUI.IndentLevelScope())
                    {
                        rain.nearXZJitter.x = EditorGUILayout.Slider("左右随机 X（±%）",rain.nearXZJitter.x * 100f,0f,50f) / 100f;
                        rain.nearXZJitter.y = EditorGUILayout.Slider("前后随机 Z（±%）",rain.nearXZJitter.y * 100f,0f,50f) / 100f;
                        EditorGUILayout.HelpBox("按每颗近景陨石的投影深度计算偏移，方向以镜头在地面上的朝向为准。两项设为 0 可恢复原分布。",MessageType.None);
                        rain.closeCount = EditorGUILayout.IntSlider("其中靠近镜头的数量",Mathf.Min(rain.closeCount,rain.near.count),0,rain.near.count);
                        if (rain.closeCount > 0) rain.closeRatio = EditorGUILayout.Slider("固定距离比例",rain.closeRatio,0.35f,1f);
                        EditorGUILayout.HelpBox("比例越小，选中的陨石看起来越大。全程保持同一比例，1 为原距离。",MessageType.None);
                    }
                }
                DrawRainLayer("中景 · LOD1",ref showRainMid,ref rain.mid,48);
                if (showRainMid)
                {
                    using (new EditorGUI.IndentLevelScope())
                    {
                        rain.simpleMidRain = !EditorGUILayout.Toggle(new GUIContent("增强中景火焰","恢复火焰扰动，激波半径增加 25%，保留 LOD1 网格。"),!rain.simpleMidRain);
                        rain.midSmoke = EditorGUILayout.Toggle("中景烟火拖尾",rain.midSmoke);
                        using (new EditorGUI.DisabledScope(!rain.midSmoke))
                            rain.midSmokeWidth = EditorGUILayout.Slider("中景烟尾宽度",rain.midSmokeWidth,0.01f,4f);
                    }
                }
                DrawRainLayer("远景 · LOD2",ref showRainFar,ref rain.far,96);
                showRainMotion = EditorGUILayout.Foldout(showRainMotion,"分布与飞行",true);
                if (showRainMotion)
                {
                    rain.seed = EditorGUILayout.IntField("第二镜随机种子",rain.seed);
                    rain.heightJitter = EditorGUILayout.Slider("高度随机幅度",rain.heightJitter,0f,2f);
                    rain.sizeRange = RainRange("大小随机倍率（小 / 大）",rain.sizeRange,0.1f,3f);
                    rain.lead = RainRange("预飞时间（秒，短 / 长）",rain.lead,0f,2f);
                    rain.initialSpeed = RainRange("初速倍率（慢 / 快）",rain.initialSpeed,0.05f,1.9f);
                }
                showRainSmoke = EditorGUILayout.Foldout(showRainSmoke,"近景烟尾",true);
                if (showRainSmoke)
                {
                    smoke = (Transform)EditorGUILayout.ObjectField("粒子子物体",smoke,typeof(Transform),true);
                    rain.smokeWidth = EditorGUILayout.Slider("烟尾宽度倍率",rain.smokeWidth,0.01f,2f);
                    rain.smokeLifetime = EditorGUILayout.Slider("烟雾寿命倍率",rain.smokeLifetime,0.05f,3f);
                }
                showRainFragments = EditorGUILayout.Foldout(showRainFragments,"近景次生陨石",true);
                if (showRainFragments)
                {
                    rain.fragments = EditorGUILayout.Toggle("显示次生碎片",rain.fragments);
                    using (new EditorGUI.DisabledScope(!rain.fragments))
                    {
                        rain.fragmentLife = EditorGUILayout.Slider("基础寿命（秒）",rain.fragmentLife,0.1f,2f);
                        rain.fragmentSpeed = EditorGUILayout.Slider("相对母体速度倍率",rain.fragmentSpeed,0f,3f);
                        rain.fragmentNoise = EditorGUILayout.Slider("扰动倍率",rain.fragmentNoise,0f,4f);
                        rain.fragmentTrail = EditorGUILayout.Slider("拖尾寿命占比",rain.fragmentTrail,0f,1f);
                    }
                }
            }
            if (!EditorGUI.EndChangeCheck()) return;
            if (!timingChanged && enabled == track.enabled && template == track.templateOverride && smoke == track.rainSmokeSource &&
                preview == track.previewInEditMode && simulate == track.simulateParticlesInEditMode && masterBrightness == track.masterBrightness && rain.Equals(track.settings)) return;
            Undo.RecordObject(ctrl,"调整第二镜陨石雨");
            if (timingChanged)
            {
                track.customTiming = customTiming;
                track.startTime = rainStart;
                track.endTime = rainEnd;
            }
            track.enabled = enabled;
            track.templateOverride = template;
            track.previewInEditMode = preview;
            track.simulateParticlesInEditMode = simulate;
            track.rainSmokeSource = smoke;
            track.masterBrightness = masterBrightness;
            track.settings = rain;
            ctrl.RefreshStage2Rain();
            ctrl.previewInEditMode = true;
            ctrl.Evaluate(ctrl.currentTime);
            EditorUtility.SetDirty(ctrl);
            SceneView.RepaintAll();
            EditorApplication.QueuePlayerLoopUpdate();
            repaint?.Invoke();
        }
    }

    private void DrawMeteorSwarmDetail(BurstSequenceController ctrl, System.Action repaint)
    {
        var ms = ctrl.meteorSwarm;
        if (ms == null) return;
        if (ms.diveProgressCurve == null || ms.diveProgressCurve.length == 0)
        {
            ms.diveProgressCurve = BurstSequenceController.MeteorSwarmTrack.CreateDefaultDiveCurve();
        }

        Transform resolvedTpl = ctrl.ResolveSwarmTemplate();
        MeteorBowShock tplBowShock = resolvedTpl != null ? resolvedTpl.GetComponentInChildren<MeteorBowShock>(includeInactive: true) : null;
        var lodStats = ctrl.LastSwarmLodStats;

        using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                Rect badge = GUILayoutUtility.GetRect(8f, 18f, GUILayout.Width(8f));
                if (Event.current.type == EventType.Repaint) EditorGUI.DrawRect(badge, new Color(0.76f, 0.66f, 1.00f));
                EditorGUILayout.LabelField("当前选中：第一镜流星群", EditorStyles.boldLabel);
                GUILayout.FlexibleSpace();

                if (GUILayout.Button("重置 1.55-2.80s", EditorStyles.miniButtonLeft, GUILayout.Width(92)))
                {
                    Undo.RecordObject(ctrl, "Reset Meteor Swarm Preset");
                    ms.ResetToDefault(1.55f, 2.80f);
                    ctrl.previewInEditMode = true;
                    ctrl.Evaluate(ctrl.currentTime);
                    EditorUtility.SetDirty(ctrl);
                    SceneView.RepaintAll();
                    EditorApplication.QueuePlayerLoopUpdate();
                    repaint?.Invoke();
                }

                if (GUILayout.Button("随机换一批", EditorStyles.miniButtonMid, GUILayout.Width(72)))
                {
                    Undo.RecordObject(ctrl, "Shuffle Meteor Swarm Seed");
                    ms.randomSeed = (ms.randomSeed + 17) % 9999;
                    ctrl.previewInEditMode = true;
                    ctrl.Evaluate(ctrl.currentTime);
                    EditorUtility.SetDirty(ctrl);
                    SceneView.RepaintAll();
                    EditorApplication.QueuePlayerLoopUpdate();
                    repaint?.Invoke();
                }

                if (GUILayout.Button("重建对象池", EditorStyles.miniButtonRight, GUILayout.Width(72)))
                {
                    ctrl.RebuildMeteorSwarmPool();
                    ctrl.Evaluate(ctrl.currentTime);
                    SceneView.RepaintAll();
                    EditorApplication.QueuePlayerLoopUpdate();
                    repaint?.Invoke();
                }
            }

            EditorGUILayout.HelpBox(
                $"实时统一距离 LOD（含顶中 YHSmoke）：当前活跃 {lodStats.totalActive} 颗  |  LOD0(近景满血): {lodStats.lod0Count}  |  LOD1(中景): {lodStats.lod1Count}  |  LOD2(远景): {lodStats.lod2Count}  |  超远剔除: {lodStats.culledCount}\n"
                + "第一镜流星群按相机距离切换 LOD。",
                MessageType.Info);

            EditorGUILayout.LabelField("第一镜模板与飞行参数",EditorStyles.boldLabel);
            EditorGUI.BeginChangeCheck();

            Transform newTemplate = (Transform)EditorGUILayout.ObjectField("实例化模板（留空自动复用 YHSmoke）", ms.templateOverride, typeof(Transform), true);

            float s = ms.startTime;
            float end = ms.endTime;
            float sliderMax = Mathf.Max(ctrl.totalDuration, end, 0.2f);
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.PrefixLabel("起止时间 (s)");
                s = EditorGUILayout.FloatField(s, GUILayout.Width(48));
                EditorGUILayout.MinMaxSlider(ref s, ref end, 0f, sliderMax);
                end = EditorGUILayout.FloatField(end, GUILayout.Width(48));
            }
            s = Mathf.Clamp(s, 0f, Mathf.Max(0f, sliderMax - 0.05f));
            end = Mathf.Clamp(end, s + 0.05f, Mathf.Max(sliderMax, end));

            bool newEditPreview;
            bool newSimParticles;
            using (new EditorGUILayout.HorizontalScope())
            {
                newEditPreview = EditorGUILayout.ToggleLeft("编辑模式实时预览", ms.previewInEditMode, GUILayout.Width(134));
                newSimParticles = EditorGUILayout.ToggleLeft("编辑模式模拟烟雾与碎片粒子", ms.simulateParticlesInEditMode);
            }

            EditorGUILayout.Space(2);
            EditorGUILayout.LabelField("群落规模与错峰节奏", EditorStyles.miniBoldLabel);
            int newCount = EditorGUILayout.IntSlider("伴随流星数量 (颗)", ms.meteorCount, 1, 24);

            int newSeed = EditorGUILayout.IntField("第一镜随机种子", ms.randomSeed);
            float newStagger = EditorGUILayout.Slider("错峰入场分散度", ms.staggerSpread, 0f, 0.75f);
            float newOverallScale = EditorGUILayout.Slider("群落整体大小倍率", ms.overallScale, 0.1f, 6f);
            Vector2 newScaleRange = EditorGUILayout.Vector2Field("单颗随机大小区间 (最小 / 最大)", ms.scaleRange);

            EditorGUILayout.Space(2);
            EditorGUILayout.LabelField("3D 直线环形流星雨布局", EditorStyles.miniBoldLabel);
            Vector2 newRingRadius = EditorGUILayout.Vector2Field("入场环形屏幕半径 (内圈 / 外圈)", ms.startRingRadius);
            float newSpread = EditorGUILayout.Slider("终点径向外扩倍率", ms.outwardSpread, 0.8f, 3.0f);
            float newVertDrop = EditorGUILayout.Slider("终点额外重力下沉", ms.verticalDrop, -0.6f, 0.6f);
            float newTopNotch = EditorGUILayout.Slider("顶部主角避让半角 (度)", ms.topNotchDegrees, 0f, 90f);
            Vector2 newSpawnDist = EditorGUILayout.Vector2Field("起点深度距离区间 (米，近 / 远)", ms.spawnDistanceRange);
            Vector2 newEndDist = EditorGUILayout.Vector2Field("终点深度距离区间 (米，近 / 远)", ms.endDistanceRange);
            AnimationCurve newDiveCurve = EditorGUILayout.CurveField("直线推进进度曲线", ms.diveProgressCurve, new Color(0.80f, 0.70f, 1.00f), new Rect(0f, 0f, 1f, 1.1f), GUILayout.Height(32));
            bool newAlignFwd = EditorGUILayout.ToggleLeft("自动对齐激波鼻尖 (-Z) 沿直线飞行", ms.alignMeteorForward);
            Vector3 newSpin = EditorGUILayout.Vector3Field("岩体翻滚角速度 (度/秒)", ms.rockSpinSpeed);

            if (EditorGUI.EndChangeCheck())
            {
                Undo.RecordObject(ctrl, "Edit Meteor Swarm Track");
                ms.templateOverride = newTemplate;
                ms.startTime = Mathf.Round(s * 100f) * 0.01f;
                ms.endTime = Mathf.Round(end * 100f) * 0.01f;
                ms.previewInEditMode = newEditPreview;
                ms.simulateParticlesInEditMode = newSimParticles;
                ms.meteorCount = newCount;
                ms.randomSeed = newSeed;
                ms.staggerSpread = newStagger;
                ms.overallScale = newOverallScale;
                ms.scaleRange = newScaleRange;
                ms.startRingRadius = newRingRadius;
                ms.outwardSpread = newSpread;
                ms.verticalDrop = newVertDrop;
                ms.topNotchDegrees = newTopNotch;
                ms.spawnDistanceRange = newSpawnDist;
                ms.endDistanceRange = newEndDist;
                ms.diveProgressCurve = newDiveCurve;
                ms.alignMeteorForward = newAlignFwd;
                ms.rockSpinSpeed = newSpin;
                ctrl.previewInEditMode = true;
                ctrl.Evaluate(ctrl.currentTime);
                EditorUtility.SetDirty(ctrl);
                SceneView.RepaintAll();
                EditorApplication.QueuePlayerLoopUpdate();
                repaint?.Invoke();
            }

            if (tplBowShock != null)
            {
                EditorGUILayout.Space(4);
                EditorGUILayout.LabelField("统一距离 LOD 阈值（同步作用于主角 + 全部伴随 YHSmoke）", EditorStyles.miniBoldLabel);
                EditorGUI.BeginChangeCheck();
                bool newSyncSmoke = EditorGUILayout.ToggleLeft("联动父级 YHSmoke 浓烟粒子随距离切 LOD", tplBowShock.syncParentSmokeLod);
                float newLod1 = EditorGUILayout.Slider("LOD 1 切换距离 (米)", tplBowShock.lod1Distance, 15f, 500f);
                float newLod2 = EditorGUILayout.Slider("LOD 2 切换距离 (米)", Mathf.Max(tplBowShock.lod2Distance, newLod1 + 5f), newLod1 + 5f, 700f);
                float newCull = EditorGUILayout.Slider("最远剔除距离 (米)", Mathf.Max(tplBowShock.cullDistance, newLod2 + 10f), newLod2 + 10f, 1000f);
                float newSmokeL1 = EditorGUILayout.Slider("浓烟 LOD 1 发射倍率", tplBowShock.smokeLod1EmissionScale, 0.1f, 1f);
                float newSmokeL2 = EditorGUILayout.Slider("浓烟 LOD 2 发射倍率", tplBowShock.smokeLod2EmissionScale, 0.05f, 1f);
                if (EditorGUI.EndChangeCheck())
                {
                    Undo.RecordObject(tplBowShock, "Edit Unified YHSmoke Distance LOD");
                    ctrl.SyncUnifiedLodThresholds(newLod1, newLod2, newCull, newSyncSmoke, newSmokeL1, newSmokeL2);
                    EditorUtility.SetDirty(tplBowShock);
                    ctrl.Evaluate(ctrl.currentTime);
                    SceneView.RepaintAll();
                    EditorApplication.QueuePlayerLoopUpdate();
                    repaint?.Invoke();
                }
            }
            else if (resolvedTpl == null)
            {
                EditorGUILayout.HelpBox("当前未在场景中找到 YHSmoke 模板，请确认 Hierarchy 中存在 YHSmoke 或手动拖入上方模板槽位。", MessageType.Warning);
            }
        }
    }

    //--------------------第三镜分组与会话折叠状态--------------------
    private static readonly string[] Stage3FoldKeys =
    {
        "Meteor", "Post", "Wind", "WindMaps", "WindShape", "WindStyle", "Wave", "WaveMaps", "WaveShape",
        "WaveMotion", "WaveColors", "WaveLighting", "Rain", "Mid", "Trail", "Far", "Ground", "Camera"
    };

    private static bool Stage3Fold(string key, string title)
    {
        string id = "TA_Stage3Fold_" + key;
        bool open = SessionState.GetBool(id, key == "Rain" || key == "Mid");
        bool changed = GUI.changed;
        bool next = EditorGUILayout.Foldout(open, title, true);
        GUI.changed = changed;
        if (next != open) SessionState.SetBool(id, next);
        return next;
    }

    private void DrawStage3MeteorDetail(BurstSequenceController ctrl, System.Action repaint)
    {
        var gm = ctrl.giantMeteor;
        if (gm == null) return;
        ctrl.EnsureStage3Post();
        gm.EnsureStage3RainLayers();
        gm.EnsureFloatSettings();
        gm.EnsureStage3GroundWaveLighting();
        bool edited = false;

        void Record()
        {
            if (!edited) Undo.RecordObject(ctrl, "Edit Giant Meteor Stage 3 Composition");
            edited = true;
        }

        void Apply<T>(ref T field, T next)
        {
            if (!EditorGUI.EndChangeCheck() || System.Collections.Generic.EqualityComparer<T>.Default.Equals(field, next)) return;
            Record();
            field = next;
        }

        void Slider(string title, ref float field, float min, float max)
        {
            EditorGUI.BeginChangeCheck();
            Apply(ref field, EditorGUILayout.Slider(title, field, min, max));
        }

        void Toggle(string title, ref bool field)
        {
            EditorGUI.BeginChangeCheck();
            Apply(ref field, EditorGUILayout.Toggle(title, field));
        }

        bool Header(string key, string title, string summary, ref bool enabled)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                bool open = Stage3Fold(key, title);
                GUILayout.Label(summary, EditorStyles.miniLabel, GUILayout.ExpandWidth(false));
                EditorGUI.BeginChangeCheck();
                Apply(ref enabled, GUILayout.Toggle(enabled, GUIContent.none, GUILayout.Width(18f)));
                return open;
            }
        }

        void DrawRainLayer(string key, string title, ref BurstSequenceController.Stage3BgRainLayer layer)
        {
            if (!Header(key, title, $"{layer.count} 颗", ref layer.enabled)) return;
            using (new EditorGUI.IndentLevelScope())
            using (new EditorGUI.DisabledScope(!layer.enabled))
            {
                EditorGUI.BeginChangeCheck();
                Apply(ref layer.count, EditorGUILayout.IntSlider("陨石数量", layer.count, 0, 64));
                EditorGUI.BeginChangeCheck();
                Vector2 range = EditorGUILayout.Vector2Field("深度倍率（近 / 远）", layer.depthMulRange);
                range.x = Mathf.Max(1.05f, range.x);
                range.y = Mathf.Max(range.x, range.y);
                Apply(ref layer.depthMulRange, range);
                Slider("亮度", ref layer.brightness, 0.05f, 4f);
                Slider("透明度", ref layer.opacity, 0f, 1f);
                EditorGUI.BeginChangeCheck();
                Apply(ref layer.tint, EditorGUILayout.ColorField("色调", layer.tint));
                Slider("宽度倍率", ref layer.widthScale, 0.05f, 2f);
                Slider("长度倍率", ref layer.lengthScale, 0.2f, 6f);
                Slider("下落速度", ref layer.fallSpeed, 0.05f, 3f);
                Slider("水平铺展", ref layer.halfWidth, 0.25f, 1f);
                Slider("边缘微倾角", ref layer.maxTiltDeg, 0f, 18f);
                Slider("横向聚散度", ref layer.scatter, 0f, 1f);
                Slider("粗细与长短随机度", ref layer.sizeVariation, 0f, 0.8f);
            }
        }

        Toggle("启用第三镜压顶构图", ref gm.stage3Enabled);
        using (new EditorGUILayout.HorizontalScope())
        {
            bool changed = GUI.changed;
            bool expand = GUILayout.Button("全部展开", EditorStyles.miniButtonLeft);
            bool collapse = GUILayout.Button("全部收起", EditorStyles.miniButtonRight);
            GUI.changed = changed;
            if (expand || collapse)
                foreach (string key in Stage3FoldKeys) SessionState.SetBool("TA_Stage3Fold_" + key, expand);
        }

        using (new EditorGUI.DisabledScope(!gm.stage3Enabled))
        {
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            if (Header("Meteor", "主陨石压顶与泛光", "火焰与气浪壳", ref gm.stage3EnableMeteorVfx))
            {
                using (new EditorGUI.DisabledScope(!gm.stage3EnableMeteorVfx))
                    Slider("气浪前倾角（°；正值压向底弧）", ref gm.stage3VaporTiltDeg, -60f, 60f);
                Slider("底部球体金光强度", ref gm.stage3BottomGlowStrength, 0f, 5f);
                Slider("第三镜泛光强度", ref gm.stage3BloomIntensity, 0f, 3f);
                Slider("第三镜泛光扩散范围", ref gm.stage3BloomScatter, 0.3f, 0.96f);
                EditorGUI.BeginChangeCheck();
                Apply(ref gm.stage3BloomTint, EditorGUILayout.ColorField("第三镜泛光染色", gm.stage3BloomTint));
                Slider("第三镜风暴云提亮", ref gm.stage3StormGlowBoost, -30f, 80f);
            }

            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            if (Header("Post", "第三镜压境后处理（独立参数）", ctrl.stage3PostCustomTiming ? "自定义时间" : "跟随第三镜", ref ctrl.stage3DescentPost.enabled))
            {
                if (GUILayout.Button("从二镜复制参数", EditorStyles.miniButton))
                {
                    Record();
                    ctrl.CopyStage3Post();
                }
                bool wasCustom = ctrl.stage3PostCustomTiming;
                Toggle("自定义起止时间", ref ctrl.stage3PostCustomTiming);
                if (!wasCustom && ctrl.stage3PostCustomTiming)
                {
                    ctrl.stage3DescentPost.startTime = gm.stage3StartTime;
                    ctrl.stage3DescentPost.endTime = gm.stage3EndTime;
                }
                Slider("第三镜后处理强度倍率", ref gm.stage3PostIntensity, 0f, 1.5f);
                DrawMeteorPostFields(ctrl, repaint, ctrl.stage3DescentPost, true, ctrl.stage3PostCustomTiming);
            }

            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            if (Header("Ground", "地面碎裂（沿用二镜末态）", $"岩浆 {gm.stage3LavaGlow:0.##}×", ref gm.stage3ReuseGround))
            using (new EditorGUI.DisabledScope(!gm.stage3ReuseGround))
            {
                Toggle("二、三镜细碎地面（关闭用 192 块）", ref gm.stage3DetailedGround);
                Toggle("第三镜碎石浮空上升", ref gm.stage3FloatEnabled);
                using (new EditorGUI.DisabledScope(!gm.stage3FloatEnabled))
                {
                    float earliest = gm.stage3StartTime + 0.05f;
                    Slider("完全升起时间（秒）", ref gm.stage3FloatRiseEndTime, earliest, Mathf.Max(earliest, gm.stage3EndTime));
                    Slider("升起后悬停微飘强度", ref gm.stage3FloatHoverDrift, 0f, 0.6f);
                    Slider("顶面朝向摄像机倾角（°）", ref gm.stage3FloatFaceCamDeg, 0f, 75f);
                    Slider("浮空石块余烬保留强度", ref gm.stage3FloatEmberKeep, 0f, 1f);
                    Slider("碎石随机缩放差异度", ref gm.stage3FloatScaleVariation, 0f, 1f);
                    Slider("大平石比例", ref gm.stage3FloatFlatRatio, 0f, 0.7f);
                    using (new EditorGUI.DisabledScope(gm.stage3FloatFlatRatio <= 0f))
                    {
                        Slider("大平石水平展宽（XZ）", ref gm.stage3FloatFlatWidth, 1f, 2.5f);
                        Slider("大平石厚度倍率（Y）", ref gm.stage3FloatFlatThickness, 0.15f, 1f);
                    }
                    Slider("浮空上升幅度（米）", ref gm.stage3FloatHeight, 0f, 8f);
                    Slider("不同地点幅度差异", ref gm.stage3FloatVariation, 0f, 1f);
                    Slider("小碎石额外飘升倍率", ref gm.stage3FloatSmall, 0f, 3f);
                    Slider("起飞时间错开幅度", ref gm.stage3FloatDelay, 0f, 0.8f);
                    Slider("上升曲线幂次", ref gm.stage3FloatPower, 0.4f, 3f);
                    Slider("浮空旋转角度（°）", ref gm.stage3FloatRotation, 0f, 45f);
                    Slider("近镜头保护距离（米）", ref gm.stage3FloatGuard, 2f, 16f);
                }
                Toggle("延续坑沿立体大岩板", ref gm.stage3KeepRidges);
                using (new EditorGUI.DisabledScope(!gm.stage3KeepRidges))
                {
                    Toggle("保持翘起峰值不回落", ref gm.stage3PeakRidges);
                    Slider("第三镜坑沿岩板翘起倍率", ref gm.stage3RidgeLift, 0f, 3f);
                }
                Slider("第三镜底层碎板错位 / 倾斜倍率", ref gm.stage3SlabLift, 0f, 3f);
                Slider("地面暖金烤色强度", ref gm.stage3GroundWarmStrength, 0f, 1f);
                Slider("石块太阳金边强度", ref gm.stage3GroundSunRim, 0f, 1.5f);
                EditorGUI.BeginChangeCheck();
                Apply(ref gm.stage3HorizonFogColor, EditorGUILayout.ColorField("远景地平线暖雾色", gm.stage3HorizonFogColor));
                EditorGUI.BeginChangeCheck();
                Vector2 fog = EditorGUILayout.Vector2Field("远景暖雾起止距离（近 / 远）", gm.stage3HorizonFogRange);
                fog.x = Mathf.Max(0f, fog.x);
                fog.y = Mathf.Max(fog.x + 0.1f, fog.y);
                Apply(ref gm.stage3HorizonFogRange, fog);
                Toggle("岩浆流动", ref gm.stage3LavaFlow);
                Slider("第三镜岩浆发光倍率", ref gm.stage3LavaGlow, 0f, 3f);
                Toggle("关闭第三镜碎板阴影", ref gm.stage3DisableGroundShadows);
            }

            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            if (Header("Wind", "辐射风带", $"风速 {gm.stage3WindSpeed:0.##}×", ref gm.stage3WindEnabled))
            using (new EditorGUI.DisabledScope(!gm.stage3WindEnabled))
            {
                if (Stage3Fold("WindMaps", "基础与贴图"))
                using (new EditorGUI.IndentLevelScope())
                {
                    Toggle("持续流动预览（暂停也流动）", ref gm.stage3WindContinuousFlow);
                    EditorGUI.BeginChangeCheck();
                    Apply(ref gm.stage3WindTexture, (Texture2D)EditorGUILayout.ObjectField("风带三通道图 (R切边 G云絮 B柔缕)", gm.stage3WindTexture, typeof(Texture2D), false));
                    EditorGUI.BeginChangeCheck();
                    Apply(ref gm.stage3WindNoiseTexture, (Texture2D)EditorGUILayout.ObjectField("噪声三通道图 (R大团 G撕裂 B丝纹)", gm.stage3WindNoiseTexture, typeof(Texture2D), false));
                }
                if (Stage3Fold("WindShape", "形状与构图"))
                using (new EditorGUI.IndentLevelScope())
                {
                    EditorGUI.BeginChangeCheck();
                    Apply(ref gm.stage3WindOriginOffset, EditorGUILayout.Vector3Field("风源圆心偏移（相对相机）", gm.stage3WindOriginOffset));
                    Slider("中心留空半径", ref gm.stage3WindBottomRadius, 0.5f, 20f);
                    Slider("中心出口错落度", ref gm.stage3WindInnerJitter, 0f, 1.5f);
                    Slider("中心推远纵深", ref gm.stage3WindCenterDepth, 0f, 100f);
                    Slider("横向放射半径", ref gm.stage3WindTopRadius, 10f, 120f);
                    Slider("纵向放射半径", ref gm.stage3WindHeight, 10f, 100f);
                    Slider("放射张角（°）", ref gm.stage3WindArcAngleDeg, 120f, 360f);
                    Slider("迎面前倾深度", ref gm.stage3WindDepthScale, 0f, 1.2f);
                    Slider("后期下压外扩", ref gm.stage3WindFlattenAmount, 0f, 0.6f);
                }
                if (Stage3Fold("WindStyle", "节奏、风格与颜色"))
                using (new EditorGUI.IndentLevelScope())
                {
                    Slider("风速倍率", ref gm.stage3WindSpeed, 0.1f, 10f);
                    Slider("风带横向平铺", ref gm.stage3WindWideTileU, 0.25f, 3f);
                    Slider("柔光风带强度", ref gm.stage3WindWideStrength, 0f, 2.5f);
                    Slider("云絮风带强度", ref gm.stage3WindCloudStrength, 0f, 2.5f);
                    Slider("内部撕裂细节", ref gm.stage3WindDetailStrength, 0f, 1.5f);
                    Slider("中等柔缕强度", ref gm.stage3WindFineStrength, 0f, 2f);
                    Slider("雾底强度", ref gm.stage3WindMistStrength, 0f, 1.5f);
                    Slider("留白裁切阈值", ref gm.stage3WindCutThreshold, 0.02f, 0.65f);
                    EditorGUI.BeginChangeCheck();
                    Apply(ref gm.stage3WindNearColor, EditorGUILayout.ColorField("近端颜色与透明度", gm.stage3WindNearColor));
                    EditorGUI.BeginChangeCheck();
                    Apply(ref gm.stage3WindFarColor, EditorGUILayout.ColorField("远端颜色", gm.stage3WindFarColor));
                    Slider("整体透明度", ref gm.stage3WindOpacity, 0f, 1f);
                }
            }

            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            if (Header("Wave", "贴地金色气浪", $"流速 {gm.stage3GroundWaveSpeed:0.##}×", ref gm.stage3GroundWaveEnabled))
            using (new EditorGUI.DisabledScope(!gm.stage3GroundWaveEnabled))
            {
                if (GUILayout.Button("一键套用「白厄 PV 奶金合围」预设"))
                {
                    Record();
                    gm.stage3GroundWaveCenterGap = 0.65f;
                    gm.stage3GroundWaveWingWidth = 5.2f;
                    gm.stage3GroundWaveOriginOffset.y = -2.9f;
                    gm.stage3GroundWaveCoreColor = new Color(1.65f, 1.48f, 1.12f);
                    gm.stage3GroundWaveMidColor = new Color(1f, 0.80f, 0.40f);
                    gm.stage3GroundWaveShadowColor = new Color(0.96f, 0.56f, 0.24f);
                    gm.stage3GroundWaveGroundEdgeColor = new Color(0.95f, 0.64f, 0.30f);
                    gm.stage3GroundWaveBackDustColor = new Color(1f, 0.76f, 0.48f);
                    gm.stage3GroundWaveEdgeSoftness = 0.16f;
                    gm.stage3GroundWaveDetailStrength = 0.35f;
                    gm.stage3GroundWaveBottomLightScale = 0.72f;
                    gm.stage3GroundWaveTopLightScale = 1.85f;
                    gm.stage3GroundWaveSoftDepthFade = 2.8f;
                    gm.stage3GroundWaveContactGlow = 0.35f;
                }
                Toggle("持续流动预览，暂停也流动", ref gm.stage3GroundWaveContinuousFlow);
                if (GUILayout.Button("一键套用「贴地斜冲向镜头」默认构图"))
                {
                    Record();
                    gm.stage3GroundWaveOriginOffset = new Vector3(0f, -2.6f, 34f);
                    gm.stage3GroundWaveCenterGap = 1.4f;
                    gm.stage3GroundWaveWingWidth = 6.2f;
                    gm.stage3GroundWaveInnerHeight = 1.5f;
                    gm.stage3GroundWaveOuterHeight = 6.2f;
                    gm.stage3GroundWaveBaseLift = 0f;
                    gm.stage3GroundWaveUpCurvePower = 1.65f;
                    gm.stage3GroundWaveSweepForward = 32f;
                    gm.stage3GroundWaveCurlBack = 2.6f;
                    gm.stage3GroundWaveBackLayerDepth = 1.6f;
                }
                if (Stage3Fold("WaveMaps", "贴图"))
                using (new EditorGUI.IndentLevelScope())
                {
                    EditorGUI.BeginChangeCheck();
                    Apply(ref gm.stage3GroundWaveStyleTexture, (Texture2D)EditorGUILayout.ObjectField("外观与体积 RGBA 图", gm.stage3GroundWaveStyleTexture, typeof(Texture2D), false));
                    EditorGUI.BeginChangeCheck();
                    Apply(ref gm.stage3GroundWaveControlTexture, (Texture2D)EditorGUILayout.ObjectField("控制与噪声 RGBA 图", gm.stage3GroundWaveControlTexture, typeof(Texture2D), false));
                }
                if (Stage3Fold("WaveShape", "形状与透视构图"))
                using (new EditorGUI.IndentLevelScope())
                {
                    EditorGUI.BeginChangeCheck();
                    Apply(ref gm.stage3GroundWaveOriginOffset, EditorGUILayout.Vector3Field("远端爆发起点偏移（相对相机）", gm.stage3GroundWaveOriginOffset));
                    Slider("中心留空半宽", ref gm.stage3GroundWaveCenterGap, 0f, 10f);
                    Slider("近端横向展宽（调左右张角）", ref gm.stage3GroundWaveWingWidth, 2f, 50f);
                    Slider("远端起始浪高", ref gm.stage3GroundWaveInnerHeight, 0.3f, 8f);
                    Slider("近端翻卷浪高", ref gm.stage3GroundWaveOuterHeight, 2f, 25f);
                    Slider("近端底边高低偏移", ref gm.stage3GroundWaveBaseLift, -10f, 12f);
                    Slider("近大远小透视分布", ref gm.stage3GroundWaveUpCurvePower, 0.5f, 3f);
                    Slider("迎面向镜头冲刺纵深", ref gm.stage3GroundWaveSweepForward, 0f, 80f);
                    Slider("浪脊向外翻开弧度", ref gm.stage3GroundWaveCurlBack, -6f, 12f);
                    Slider("后层浮尘外扩间距", ref gm.stage3GroundWaveBackLayerDepth, 0.2f, 8f);
                    Slider("浪峰动态起伏幅度", ref gm.stage3GroundWaveCrestSwell, 0f, 1.5f);
                }
                if (Stage3Fold("WaveMotion", "动态、侵蚀与风格"))
                using (new EditorGUI.IndentLevelScope())
                {
                    Slider("气浪流速", ref gm.stage3GroundWaveSpeed, 0.1f, 6f);
                    Slider("外观横向平铺", ref gm.stage3GroundWaveStyleTileU, 0.3f, 4f);
                    Slider("噪声横向平铺", ref gm.stage3GroundWaveNoiseTileU, 0.3f, 5f);
                    Slider("样式倾向：0 锯齿 / 0.5 自动交替 / 1 饱满", ref gm.stage3GroundWaveStyleBalance, 0f, 1f);
                    Slider("UV 扭曲强度", ref gm.stage3GroundWaveDistortStrength, 0f, 1.5f);
                    Slider("边缘撕裂侵蚀", ref gm.stage3GroundWaveErosionStrength, 0f, 1.2f);
                    Slider("区域厚薄断续强度", ref gm.stage3GroundWaveRegionMaskStrength, 0f, 1f);
                    Slider("表面拉丝细节强度", ref gm.stage3GroundWaveDetailStrength, 0f, 1.5f);
                    Slider("硬切边缘阈值", ref gm.stage3GroundWaveCutThreshold, 0.05f, 0.75f);
                    Slider("边缘羽化宽度", ref gm.stage3GroundWaveEdgeSoftness, 0.015f, 0.35f);
                    Slider("外沿微尘拖尾强度", ref gm.stage3GroundWaveDustFringeStrength, 0f, 1.5f);
                    Slider("底部边缘扰动强度", ref gm.stage3GroundWaveBottomEdgeNoise, 0f, 2f);
                }
                if (Stage3Fold("WaveColors", "颜色与不透明度"))
                using (new EditorGUI.IndentLevelScope())
                {
                    EditorGUI.BeginChangeCheck();
                    Apply(ref gm.stage3GroundWaveCoreColor, EditorGUILayout.ColorField(new GUIContent("浪脊奶白金高光"), gm.stage3GroundWaveCoreColor, true, false, true));
                    EditorGUI.BeginChangeCheck();
                    Apply(ref gm.stage3GroundWaveMidColor, EditorGUILayout.ColorField(new GUIContent("浪身暖金主体"), gm.stage3GroundWaveMidColor, true, false, false));
                    EditorGUI.BeginChangeCheck();
                    Apply(ref gm.stage3GroundWaveShadowColor, EditorGUILayout.ColorField(new GUIContent("内部暖橘棕暗褶"), gm.stage3GroundWaveShadowColor, true, false, false));
                    EditorGUI.BeginChangeCheck();
                    Apply(ref gm.stage3GroundWaveGroundEdgeColor, EditorGUILayout.ColorField(new GUIContent("贴地根部压暗暖色"), gm.stage3GroundWaveGroundEdgeColor, true, false, false));
                    EditorGUI.BeginChangeCheck();
                    Apply(ref gm.stage3GroundWaveBackDustColor, EditorGUILayout.ColorField(new GUIContent("后层柔和浮尘颜色"), gm.stage3GroundWaveBackDustColor, true, false, false));
                    Slider("后层浮尘透明度", ref gm.stage3GroundWaveBackDustOpacity, 0f, 1f);
                    Slider("主浪整体不透明度", ref gm.stage3GroundWaveOpacity, 0f, 1f);
                }
                if (Stage3Fold("WaveLighting", "主陨石 HDR 光照与上下渐变"))
                using (new EditorGUI.IndentLevelScope())
                {
                    if (GUILayout.Button("一键解锁 HDR 顶光泛光（放开上限 + 上亮下暗）"))
                    {
                        Record();
                        gm.stage3GroundWaveSunLightColor = new Color(2.20f, 1.72f, 0.98f, 1f);
                        gm.stage3GroundWaveSunLightIntensity = 1.60f;
                        gm.stage3GroundWaveSunRimStrength = 1.80f;
                        gm.stage3GroundWaveSunWrap = 0.55f;
                        gm.stage3GroundWaveBottomLightScale = 0.48f;
                        gm.stage3GroundWaveTopLightScale = 2.00f;
                        gm.stage3GroundWaveLightStartV = 0.18f;
                        gm.stage3GroundWaveLightPower = 1.35f;
                        gm.stage3GroundWaveMaxBrightness = 6.0f;
                        gm.stage3GroundWaveLinkMeteorHeight = true;
                        gm.stage3GroundWaveMeteorHighLight = 0.48f;
                        gm.stage3GroundWaveMeteorLowLight = 2.60f;
                        gm.stage3GroundWaveMeteorHighY = 0.75f;
                        gm.stage3GroundWaveMeteorLowY = 0.48f;
                        gm.stage3GroundWaveMeteorLightPower = 1.15f;
                        gm.stage3GroundWaveHeightLinkInitialized = true;
                    }
                    EditorGUI.BeginChangeCheck();
                    Apply(ref gm.stage3GroundWaveSunLightColor, EditorGUILayout.ColorField(new GUIContent("主陨石顶光颜色 (HDR)"), gm.stage3GroundWaveSunLightColor, true, false, true));
                    Slider("主陨石顶光强度", ref gm.stage3GroundWaveSunLightIntensity, 0f, 8f);
                    Slider("浪脊薄边透光强度", ref gm.stage3GroundWaveSunRimStrength, 0f, 8f);
                    Slider("光照包覆柔度", ref gm.stage3GroundWaveSunWrap, 0.1f, 1.5f);
                    Slider("底部受光倍率（压暗下方）", ref gm.stage3GroundWaveBottomLightScale, 0.1f, 1.5f);
                    Slider("顶部受光倍率（提亮上方）", ref gm.stage3GroundWaveTopLightScale, 0.5f, 6f);
                    Slider("顶光起始高度", ref gm.stage3GroundWaveLightStartV, 0f, 0.75f);
                    Slider("地面软接触羽化距离（米）", ref gm.stage3GroundWaveSoftDepthFade, 0f, 10f);
                    Slider("石头接触泛金雾强度", ref gm.stage3GroundWaveContactGlow, 0f, 1.5f);
                    Slider("上下明暗过渡陡度", ref gm.stage3GroundWaveLightPower, 0.4f, 4f);
                    Slider("HDR 高亮上限（>1.2 触发泛光）", ref gm.stage3GroundWaveMaxBrightness, 0.8f, 16f);
                    EditorGUILayout.Space(4f);
                    Toggle("主陨石越靠下气浪越亮", ref gm.stage3GroundWaveLinkMeteorHeight);
                    using (new EditorGUI.DisabledScope(!gm.stage3GroundWaveLinkMeteorHeight))
                    {
                        EditorGUILayout.LabelField($"当前主陨石底边高度: {ctrl.Stage3WaveMeteorBottomY:0.00}  →  联动提亮: {ctrl.Stage3WaveMeteorLightMul:0.00}×", EditorStyles.miniLabel);
                        Slider("高位亮度倍率（陨石高时）", ref gm.stage3GroundWaveMeteorHighLight, 0f, 1.5f);
                        Slider("低位最亮倍率（陨石压低时）", ref gm.stage3GroundWaveMeteorLowLight, 0.5f, 8f);
                        Slider("高位起始高度（底边 Y）", ref gm.stage3GroundWaveMeteorHighY, 0.2f, 1.0f);
                        Slider("低位最亮高度（底边 Y）", ref gm.stage3GroundWaveMeteorLowY, 0.0f, 0.9f);
                        if (gm.stage3GroundWaveMeteorHighY < gm.stage3GroundWaveMeteorLowY + 0.02f)
                            gm.stage3GroundWaveMeteorHighY = Mathf.Min(1.0f, gm.stage3GroundWaveMeteorLowY + 0.02f);
                        Slider("联动提亮曲线幂次", ref gm.stage3GroundWaveMeteorLightPower, 0.3f, 4f);
                    }
                }
            }

            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            if (Header("Rain", "背景陨石雨（中景 / 远景独立）", $"中 {gm.stage3BgRainMid.count} 颗 / 远 {gm.stage3BgRainFar.count} 颗", ref gm.stage3BgRainEnabled))
            using (new EditorGUI.DisabledScope(!gm.stage3BgRainEnabled))
            {
                Slider("陨石雨后处理影响", ref gm.stage3BgRainPostInfluence, 0f, 1f);
                Toggle("持续下落预览，暂停也下落", ref gm.stage3BgRainContinuousFlow);
                EditorGUI.BeginChangeCheck();
                Apply(ref gm.stage3BgRainSeed, EditorGUILayout.IntField("随机种子", gm.stage3BgRainSeed));
                if (GUILayout.Button("一键套用「中远景层次分明」默认预设"))
                {
                    Record();
                    gm.stage3BgRainMid = BurstSequenceController.Stage3BgRainLayer.DefaultMid;
                    gm.stage3BgRainFar = BurstSequenceController.Stage3BgRainLayer.DefaultFar;
                    gm.stage3BgRainTrailEnabled = true;
                    gm.stage3BgRainTrailRatio = 0.55f;
                    gm.stage3BgRainTrailBrightness = 0.85f;
                    gm.stage3BgRainTrailOpacity = 0.62f;
                    gm.stage3BgRainTrailTint = new Color(1f, 0.84f, 0.58f, 1f);
                    gm.stage3BgRainTrailWidthScale = 0.75f;
                    gm.stage3BgRainTrailLength = 1.15f;
                    gm.stage3BgRainTrailSpeed = 1f;
                    gm.stage3BgRainTrailFireScale = 2.4f;
                }
                DrawRainLayer("Mid", "中景陨石", ref gm.stage3BgRainMid);
                if (Header("Trail", "中景火烟拖尾", $"带尾 {gm.stage3BgRainTrailRatio:P0}", ref gm.stage3BgRainTrailEnabled))
                using (new EditorGUI.IndentLevelScope())
                using (new EditorGUI.DisabledScope(!gm.stage3BgRainTrailEnabled))
                {
                    Slider("带尾比例", ref gm.stage3BgRainTrailRatio, 0f, 1f);
                    Slider("拖尾亮度", ref gm.stage3BgRainTrailBrightness, 0.1f, 3f);
                    Slider("拖尾透明度", ref gm.stage3BgRainTrailOpacity, 0f, 1f);
                    EditorGUI.BeginChangeCheck();
                    Apply(ref gm.stage3BgRainTrailTint, EditorGUILayout.ColorField("拖尾色调", gm.stage3BgRainTrailTint));
                    Slider("粗细倍率", ref gm.stage3BgRainTrailWidthScale, 0.2f, 2.5f);
                    Slider("长度倍率", ref gm.stage3BgRainTrailLength, 0.2f, 2.5f);
                    Slider("烟丝流速", ref gm.stage3BgRainTrailSpeed, 0.05f, 3f);
                    Slider("火光衰减速度", ref gm.stage3BgRainTrailFireScale, 0.8f, 6f);
                }
                DrawRainLayer("Far", "远景陨石", ref gm.stage3BgRainFar);
            }

            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            if (Header("Camera", "时间窗口与机位", $"{gm.stage3StartTime:0.00}s ~ {gm.stage3EndTime:0.00}s · 机位", ref gm.stage3CameraEnabled))
            {
                EditorGUI.BeginChangeCheck();
                float start = Mathf.Max(0f, EditorGUILayout.FloatField("开始时间（秒）", gm.stage3StartTime));
                if (EditorGUI.EndChangeCheck() && start != gm.stage3StartTime)
                {
                    Record();
                    gm.stage3StartTime = start;
                    gm.stage3EndTime = Mathf.Max(start + 0.05f, gm.stage3EndTime);
                }
                EditorGUI.BeginChangeCheck();
                Apply(ref gm.stage3EndTime, Mathf.Max(gm.stage3StartTime + 0.05f, EditorGUILayout.FloatField("结束时间（秒）", gm.stage3EndTime)));
                Slider("起始球心仰角", ref gm.stage3ElevationStartDeg, 5f, 130f);
                Slider("结束球心仰角", ref gm.stage3ElevationEndDeg, 5f, 130f);
                Slider("起始半张角", ref gm.stage3AngularRadiusStartDeg, 8f, 66f);
                Slider("结束半张角", ref gm.stage3AngularRadiusEndDeg, 8f, 66f);
                Slider("水平偏角", ref gm.stage3YawOffsetDeg, -45f, 45f);
                Slider("坠落加速幂次", ref gm.stage3DescentPower, 0.25f, 5f);
                using (new EditorGUI.DisabledScope(!gm.stage3CameraEnabled))
                {
                    Toggle("复用相机震动", ref gm.stage3ReuseCameraShake);
                    using (new EditorGUI.DisabledScope(!gm.stage3ReuseCameraShake))
                    {
                        Slider("第三镜震动强度倍率", ref gm.stage3CameraShakeMultiplier, 0f, 2f);
                        Slider("压顶渐强倍率", ref gm.stage3CameraShakeRamp, 0f, 3f);
                    }
                    Slider("机位俯仰角 Pitch（负值抬头）", ref gm.stage3CameraPitchDeg, -85f, 45f);
                    Slider("机位水平偏角", ref gm.stage3CameraYawOffsetDeg, -45f, 45f);
                    Slider("机位 FOV", ref gm.stage3CameraFov, 20f, 135f);
                    EditorGUI.BeginChangeCheck();
                    Apply(ref gm.stage3CameraOffset, EditorGUILayout.Vector3Field("相对二镜终点偏移", gm.stage3CameraOffset));
                }
            }

        }
        if (!edited) return;
        ctrl.previewInEditMode = true;
        ctrl.Evaluate(ctrl.currentTime);
        EditorUtility.SetDirty(ctrl);
        SceneView.RepaintAll();
        EditorApplication.QueuePlayerLoopUpdate();
        repaint?.Invoke();
    }

    private void DrawGiantMeteorDetail(BurstSequenceController ctrl, System.Action repaint)
    {
        var gm = ctrl.giantMeteor;
        if (gm == null) return;

        CloudEyeScreenSpaceMeteor resolvedMeteor = ctrl.ResolveGiantMeteor();

        using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                Rect badge = GUILayoutUtility.GetRect(8f, 18f, GUILayout.Width(8f));
                if (Event.current.type == EventType.Repaint) EditorGUI.DrawRect(badge, new Color(1.00f, 0.36f, 0.24f));
                EditorGUILayout.LabelField("当前选中：★ 巨型陨石降临（爆炸后屏幕空间云洞居中）", EditorStyles.boldLabel);
                GUILayout.FlexibleSpace();
                if (GUILayout.Button("对齐爆炸后", EditorStyles.miniButtonLeft, GUILayout.Width(70)))
                {
                    Undo.RecordObject(ctrl, "Align Giant Meteor After Explosion");
                    ctrl.AlignGiantMeteorAfterExplosion();
                    ctrl.previewInEditMode = true;
                    ctrl.Evaluate(ctrl.currentTime);
                    EditorUtility.SetDirty(ctrl);
                    SceneView.RepaintAll();
                    EditorApplication.QueuePlayerLoopUpdate();
                    repaint?.Invoke();
                }
                if (GUILayout.Button("定位陨石", EditorStyles.miniButtonRight, GUILayout.Width(60)))
                {
                    if (resolvedMeteor != null)
                    {
                        Selection.activeGameObject = resolvedMeteor.gameObject;
                        EditorGUIUtility.PingObject(resolvedMeteor.gameObject);
                    }
                    else
                    {
                        CloudEyeScreenSpaceMeteorBootstrap.MenuAttachAndAlignMeteor();
                    }
                }
            }

            EditorGUILayout.HelpBox("独立控制场景中的巨型「陨石」网格：切场前（<3.05s）保持你调好的仰望顶空云洞居中；切场后（>=3.05s）自动切换为低垂压顶的超级圆弧巨星构图（支持 90° 广角大张角且永不穿切近裁面）。", MessageType.None);

            EditorGUI.BeginChangeCheck();

            CloudEyeScreenSpaceMeteor newTarget = (CloudEyeScreenSpaceMeteor)EditorGUILayout.ObjectField(
                "绑定巨型陨石（留空自动查找「陨石」）", gm.targetMeteor, typeof(CloudEyeScreenSpaceMeteor), true);

            float s = gm.startTime;
            float end = gm.endTime;
            float sliderMax = Mathf.Max(ctrl.totalDuration, end, 0.2f);
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.PrefixLabel("起止时间 (s)");
                s = EditorGUILayout.FloatField(s, GUILayout.Width(48));
                EditorGUILayout.MinMaxSlider(ref s, ref end, 0f, sliderMax);
                end = EditorGUILayout.FloatField(end, GUILayout.Width(48));
            }
            s = Mathf.Clamp(s, 0f, Mathf.Max(0f, sliderMax - 0.05f));
            end = Mathf.Clamp(end, s + 0.05f, Mathf.Max(sliderMax, end));

            AnimationCurve newScaleCurve = EditorGUILayout.CurveField(
                "屏幕比例倍率曲线 (1.0=保持陨石设定占比)", gm.scaleMultiplierCurve, new Color(1.00f, 0.56f, 0.28f), new Rect(0f, 0f, 1f, 1.4f), GUILayout.Height(36));

            Vector2 newOffsetDelta = EditorGUILayout.Vector2Field("轨道附加云洞偏移 (世界 X / Z)", gm.viewportOffsetDelta);

            bool newEditPreview;
            bool newHideOutside;
            using (new EditorGUILayout.HorizontalScope())
            {
                newEditPreview = EditorGUILayout.ToggleLeft("编辑模式实时预览", gm.previewInEditMode, GUILayout.Width(134));
                newHideOutside = EditorGUILayout.ToggleLeft("爆炸前/区间外自动隐藏", gm.hideOutsideWindow);
            }

            EditorGUILayout.Space(4);
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.LabelField("切场后（Stage-2）云洞压顶巨型天体构图", EditorStyles.miniBoldLabel);
                GUILayout.FlexibleSpace();
                if (GUILayout.Button("一键套用椭圆云洞前后包夹预设", EditorStyles.miniButton, GUILayout.Width(190)))
                {
                    Undo.RecordObject(ctrl, "Apply Giant Meteor Stage-2 Press Down Preset");
                    float cutT = ctrl.cameraCutPullback != null ? ctrl.cameraCutPullback.startTime : 3.05f;
                    gm.ApplyStage2PressDownPreset(cutT);
                    gm.endTime = Mathf.Max(gm.endTime, ctrl.totalDuration);
                    ctrl.previewInEditMode = true;
                    ctrl.Evaluate(ctrl.currentTime);
                    EditorUtility.SetDirty(ctrl);
                    SceneView.RepaintAll();
                    EditorApplication.QueuePlayerLoopUpdate();
                    repaint?.Invoke();
                    return;
                }
            }

            bool newS2Enabled = EditorGUILayout.ToggleLeft("启用切场后云洞压顶巨型覆写（3.05s 起生效，不动前段）", gm.stage2OverrideEnabled);
            bool newS2Sync = gm.stage2SyncWithCameraCut;
            float newS2Switch = gm.stage2SwitchTime;
            float newS2Elev = gm.stage2ElevationDeg;
            float newS2Lift = gm.stage2LiftDegrees;
            float newS2Radius = gm.stage2AngularRadiusDeg;
            float newS2Yaw = gm.stage2YawOffsetDeg;
            float newS2Descent = gm.stage2DescentDegrees;
            float newS2Growth = gm.stage2ScaleGrowth;
            bool newS2PureSolid = gm.stage2PureSolidEntity;
            bool newS2OverrideCloud = gm.stage2OverrideCloudComposite;
            float newS2Occ = gm.stage2CloudOcclusion;
            float newS2Glow = gm.stage2GlowWrap;
            float newS2Haze = gm.stage2AerialHaze;
            bool newS2StormOverride = gm.stage2StormCloudOverride;
            float newS2StormRadMul = gm.stage2StormRadiusMultiplier;
            float newS2StormEyeBoost = gm.stage2StormEyeRadiusBoost;
            float newS2StormFwdOff = gm.stage2StormCenterForwardOffset;
            float newS2StormHeightOff = gm.stage2StormBottomHeightOffset;
            float newS2StormDroopAdd = gm.stage2StormFunnelDroopAdd;
            float newS2StormGlowBoost = gm.stage2StormGlowBoost;
            bool newS2OverrideSkirtSpread = gm.stage2OverrideOuterSkirtSpread;
            float newS2SkirtSpreadTime = gm.stage2OuterSkirtSpreadTime;
            float newS2SkirtSpreadVal = gm.stage2StormOuterSkirtSpread;
            bool newS2AlignToMeteor = gm.stage2AlignStormToMeteor;
            float newS2AlignOffFwd = gm.stage2StormAlignOffsetForward;
            bool newS2FrontCloudOcc = gm.stage2UseStormFrontCloudOcclusion;
            float newS2FrontCloudStr = gm.stage2FrontCloudStrength;
            float newS2FrontCloudCut = gm.stage2FrontCloudCutoff;
            float newS2FrontCloudGlow = gm.stage2FrontCloudGlowWrap;
            bool newS1SkipNormal = gm.stage1SkipNormalClouds;
            bool newS2SeamlessMerge = gm.stage2SeamlessCloudMerge;
            float newS2EdgeErosion = gm.stage2EdgeErosionStrength;
            float newS2HeightMerge = gm.stage2HeightMergeStrength;

            using (new EditorGUI.DisabledScope(!newS2Enabled))
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    newS2Sync = EditorGUILayout.ToggleLeft("同步切场时间 (3.05s)", gm.stage2SyncWithCameraCut, GUILayout.Width(148));
                    using (new EditorGUI.DisabledScope(newS2Sync))
                    {
                        newS2Switch = EditorGUILayout.FloatField("手动切换秒", gm.stage2SwitchTime);
                    }
                }
                newS2Elev = EditorGUILayout.Slider("云洞圆心天空仰角 (°；40~50° 完整看清前后云)", gm.stage2ElevationDeg, 20f, 125f);
                newS2Lift = EditorGUILayout.Slider("陨石在云洞上方抬升角 (°；正值从洞顶压下)", gm.stage2LiftDegrees, -25f, 60f);
                newS2Radius = EditorGUILayout.Slider("天体视觉半张角 (°；越大弧面越宏大)", gm.stage2AngularRadiusDeg, 12f, 64f);
                newS2Yaw = EditorGUILayout.Slider("水平左右微调 (°)", gm.stage2YawOffsetDeg, -45f, 45f);
                newS2Descent = EditorGUILayout.Slider("切场后继续缓慢下压 (°)", gm.stage2DescentDegrees, -15f, 25f);
                newS2Growth = EditorGUILayout.Slider("切场后压近放大倍率增量", gm.stage2ScaleGrowth, -0.3f, 0.5f);

                newS2PureSolid = EditorGUILayout.ToggleLeft("切场后纯实体不透云（推荐：彻底关闭云纹与金光叠加）", gm.stage2PureSolidEntity);
                using (new EditorGUI.DisabledScope(newS2PureSolid))
                {
                    newS2OverrideCloud = EditorGUILayout.ToggleLeft("独立覆盖切场后的体积云融合与底部金光火环", gm.stage2OverrideCloudComposite);
                    using (new EditorGUI.DisabledScope(!newS2OverrideCloud))
                    {
                        newS2Occ = EditorGUILayout.Slider("前景云层遮挡强度", gm.stage2CloudOcclusion, 0f, 1f);
                        newS2Glow = EditorGUILayout.Slider("底边洞口金光包裹强度", gm.stage2GlowWrap, 0f, 2f);
                        newS2Haze = EditorGUILayout.Slider("高空暖雾空气透视", gm.stage2AerialHaze, 0f, 0.85f);
                    }
                }

                EditorGUILayout.Space(4);
                EditorGUILayout.LabelField("切场后（Stage-2）漩涡云环独立扩环（绝不动 3.05s 前风暴！）", EditorStyles.miniBoldLabel);
                newS2StormOverride = EditorGUILayout.ToggleLeft("启用切场后漩涡云环独立撑开/前移/压低", gm.stage2StormCloudOverride);
                using (new EditorGUI.DisabledScope(!newS2StormOverride))
                {
                    newS2StormRadMul = EditorGUILayout.Slider("风暴整体半径倍率 (调小可收进完整前唇云)", gm.stage2StormRadiusMultiplier, 0.3f, 3.2f);
                    newS2StormEyeBoost = EditorGUILayout.Slider("切场后涡眼额外增量 (微调洞口贴边)", gm.stage2StormEyeRadiusBoost, -0.35f, 0.45f);
                    newS2AlignToMeteor = EditorGUILayout.ToggleLeft("风暴中心 XZ 自动同心对齐巨型陨石（零偏移环绕陨石）", gm.stage2AlignStormToMeteor);
                    if (newS2AlignToMeteor)
                    {
                        newS2AlignOffFwd = EditorGUILayout.Slider("对齐后前后微调距离 (m；0=严格同心)", gm.stage2StormAlignOffsetForward, -15000f, 15000f);
                    }
                    else
                    {
                        newS2StormFwdOff = EditorGUILayout.Slider("风暴中心前移距离 (m；正值铺到陨石前方)", gm.stage2StormCenterForwardOffset, -15000f, 20000f);
                    }
                    newS2StormHeightOff = EditorGUILayout.Slider("风暴云底高度偏移 (m；负值压低进视野)", gm.stage2StormBottomHeightOffset, -8000f, 6000f);
                    newS2StormDroopAdd = EditorGUILayout.Slider("漏斗下垂额外增量 (m)", gm.stage2StormFunnelDroopAdd, -2500f, 3500f);
                    newS2StormGlowBoost = EditorGUILayout.Slider("切场后云壁金橙发光增益", gm.stage2StormGlowBoost, -30f, 80f);
                    newS2FrontCloudOcc = EditorGUILayout.ToggleLeft("复用风暴前侧半圈云遮挡陨石（零额外采样、后侧纯实体不透底）", gm.stage2UseStormFrontCloudOcclusion);
                    using (new EditorGUI.DisabledScope(!newS2FrontCloudOcc))
                    {
                        newS2FrontCloudStr = EditorGUILayout.Slider("前侧云遮挡实度", gm.stage2FrontCloudStrength, 0f, 1f);
                        newS2FrontCloudCut = EditorGUILayout.Slider("前侧遮挡分界偏移 (风暴半径比；正值多盖一点)", gm.stage2FrontCloudCutoff, -0.8f, 0.8f);
                        newS2FrontCloudGlow = EditorGUILayout.Slider("前侧云边火光勾边强度", gm.stage2FrontCloudGlowWrap, 0f, 1.5f);
                    }
                }
                newS2OverrideSkirtSpread = EditorGUILayout.ToggleLeft("覆写切场后风暴云裙外扩（默认 3.06s 后置 0）", gm.stage2OverrideOuterSkirtSpread);
                using (new EditorGUI.DisabledScope(!newS2OverrideSkirtSpread))
                {
                    newS2SkirtSpreadTime = EditorGUILayout.FloatField("云裙外扩覆写生效时间 (s)", gm.stage2OuterSkirtSpreadTime);
                    newS2SkirtSpreadVal = EditorGUILayout.Slider("风暴云裙外扩目标值 (外缘扩散范围)", gm.stage2StormOuterSkirtSpread, 0f, 1.5f);
                }
                newS1SkipNormal = EditorGUILayout.ToggleLeft("切场前（<3.05s）完全跳过不可见的普通云采样（纯风暴省开销）", gm.stage1SkipNormalClouds);
                newS2SeamlessMerge = EditorGUILayout.ToggleLeft("启用切场后《地平线》式风暴↔普通云无缝融合（绝不动 3.05s 前）", gm.stage2SeamlessCloudMerge);
                using (new EditorGUI.DisabledScope(!newS2SeamlessMerge))
                {
                    newS2EdgeErosion = EditorGUILayout.Slider("最外沿多频噪声侵蚀撕裂强度", gm.stage2EdgeErosionStrength, 0f, 1.6f);
                    newS2HeightMerge = EditorGUILayout.Slider("外圈云底落回普通云海拔贴合度", gm.stage2HeightMergeStrength, 0f, 1f);
                }
            }

            if (EditorGUI.EndChangeCheck())
            {
                Undo.RecordObject(ctrl, "Edit Giant Meteor Track");
                gm.targetMeteor = newTarget;
                gm.startTime = Mathf.Round(s * 100f) * 0.01f;
                gm.endTime = Mathf.Round(end * 100f) * 0.01f;
                gm.scaleMultiplierCurve = newScaleCurve;
                gm.viewportOffsetDelta = newOffsetDelta;
                gm.previewInEditMode = newEditPreview;
                gm.hideOutsideWindow = newHideOutside;
                gm.stage2OverrideEnabled = newS2Enabled;
                gm.stage2SyncWithCameraCut = newS2Sync;
                gm.stage2SwitchTime = Mathf.Max(0f, newS2Switch);
                gm.stage2ElevationDeg = newS2Elev;
                gm.stage2LiftDegrees = newS2Lift;
                gm.stage2AngularRadiusDeg = newS2Radius;
                gm.stage2YawOffsetDeg = newS2Yaw;
                gm.stage2DescentDegrees = newS2Descent;
                gm.stage2ScaleGrowth = newS2Growth;
                gm.stage2PureSolidEntity = newS2PureSolid;
                gm.stage2OverrideCloudComposite = newS2OverrideCloud;
                gm.stage2CloudOcclusion = newS2Occ;
                gm.stage2GlowWrap = newS2Glow;
                gm.stage2AerialHaze = newS2Haze;
                gm.stage2StormCloudOverride = newS2StormOverride;
                gm.stage2StormRadiusMultiplier = newS2StormRadMul;
                gm.stage2StormEyeRadiusBoost = newS2StormEyeBoost;
                gm.stage2StormCenterForwardOffset = newS2StormFwdOff;
                gm.stage2StormBottomHeightOffset = newS2StormHeightOff;
                gm.stage2StormFunnelDroopAdd = newS2StormDroopAdd;
                gm.stage2StormGlowBoost = newS2StormGlowBoost;
                gm.stage2OverrideOuterSkirtSpread = newS2OverrideSkirtSpread;
                gm.stage2OuterSkirtSpreadTime = Mathf.Max(0f, newS2SkirtSpreadTime);
                gm.stage2StormOuterSkirtSpread = newS2SkirtSpreadVal;
                gm.stage2AlignStormToMeteor = newS2AlignToMeteor;
                gm.stage2StormAlignOffsetForward = newS2AlignOffFwd;
                gm.stage2UseStormFrontCloudOcclusion = newS2FrontCloudOcc;
                gm.stage2FrontCloudStrength = newS2FrontCloudStr;
                gm.stage2FrontCloudCutoff = newS2FrontCloudCut;
                gm.stage2FrontCloudGlowWrap = newS2FrontCloudGlow;
                gm.stage1SkipNormalClouds = newS1SkipNormal;
                gm.stage2SeamlessCloudMerge = newS2SeamlessMerge;
                gm.stage2EdgeErosionStrength = newS2EdgeErosion;
                gm.stage2HeightMergeStrength = newS2HeightMerge;
                ctrl.previewInEditMode = true;
                ctrl.Evaluate(ctrl.currentTime);
                EditorUtility.SetDirty(ctrl);
                SceneView.RepaintAll();
                EditorApplication.QueuePlayerLoopUpdate();
                repaint?.Invoke();
            }

            if (resolvedMeteor != null)
            {
                EditorGUILayout.Space(4);
                EditorGUILayout.LabelField($"快捷联动「{resolvedMeteor.gameObject.name}」屏幕空间参数", EditorStyles.miniBoldLabel);
                EditorGUI.BeginChangeCheck();
                float newRatio = EditorGUILayout.Slider("正视云洞屏幕高度占比", resolvedMeteor.screenHeightRatio, 0.05f, 1.35f);
                Vector2 newBaseOffset = EditorGUILayout.Vector2Field("云洞内水平偏移 (世界 X / Z)", resolvedMeteor.viewportOffset);
                if (EditorGUI.EndChangeCheck())
                {
                    Undo.RecordObject(resolvedMeteor, "Edit Giant Meteor Screen Space Settings");
                    resolvedMeteor.screenHeightRatio = newRatio;
                    resolvedMeteor.viewportOffset = newBaseOffset;
                    EditorUtility.SetDirty(resolvedMeteor);
                    ctrl.Evaluate(ctrl.currentTime);
                    SceneView.RepaintAll();
                    EditorApplication.QueuePlayerLoopUpdate();
                    repaint?.Invoke();
                }
            }
            else
            {
                EditorGUILayout.HelpBox("当前未在场景根节点找到挂有 CloudEyeScreenSpaceMeteor 的「陨石」，点击右上角「定位陨石」即可一键挂载。", MessageType.Warning);
            }
        }
    }

    private void DrawCameraBumpySwayDetail(BurstSequenceController ctrl, System.Action repaint)
    {
        var sw = ctrl.cameraBumpySway;
        using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                Rect badge = GUILayoutUtility.GetRect(8f, 18f, GUILayout.Width(8f));
                if (Event.current.type == EventType.Repaint) EditorGUI.DrawRect(badge, new Color(0.95f, 0.78f, 0.22f));

                EditorGUILayout.LabelField("当前选中：★ 陨石压境震荡（极端环境大地重晃 + 强气浪拍击）", EditorStyles.boldLabel);

                if (GUILayout.Button("重置陨石压境默认", EditorStyles.miniButton, GUILayout.Width(112)))
                {
                    Undo.RecordObject(ctrl, "Reset Camera Bumpy Sway");
                    sw.ResetToBumpyRoadDefault(1.65f, Mathf.Max(2.2f, ctrl.totalDuration - 0.25f));
                    ctrl.previewInEditMode = true;
                    ctrl.Evaluate(ctrl.currentTime);
                    EditorUtility.SetDirty(ctrl);
                    SceneView.RepaintAll();
                    EditorApplication.QueuePlayerLoopUpdate();
                    repaint?.Invoke();
                }
            }

            EditorGUILayout.Space(2);
            EditorGUI.BeginChangeCheck();

            Camera newCam = (Camera)EditorGUILayout.ObjectField("作用相机（留空自动主相机）", sw.targetCamera, typeof(Camera), true);
            float s = sw.startTime;
            float end = sw.endTime;
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.LabelField("起止时间 (s)", GUILayout.Width(82));
                s = EditorGUILayout.FloatField(s, GUILayout.Width(58));
                EditorGUILayout.MinMaxSlider(ref s, ref end, 0f, Mathf.Max(ctrl.totalDuration, end));
                end = EditorGUILayout.FloatField(end, GUILayout.Width(58));
                if (end < s + 0.03f) end = s + 0.03f;
            }

            float newStrength = EditorGUILayout.Slider("总震荡强度", sw.overallStrength, 0f, 3f);
            float newSwayFreq = EditorGUILayout.Slider("大地低频重晃 (Hz)", sw.swayFrequency, 0.4f, 8f);
            float newBumpFreq = EditorGUILayout.Slider("气浪冲击扰动 (Hz)", sw.bumpFrequency, 0.8f, 14f);
            float newPothole = EditorGUILayout.Slider("极端气浪拍击感 (0平缓→1.5强冲击)", sw.potholeIntensity, 0f, 2f);

            EditorGUILayout.Space(2);
            float newRoll = EditorGUILayout.Slider("左右气压倾角 Roll (度)", sw.rollDegrees, 0f, 15f);
            float newPitch = EditorGUILayout.Slider("上下重震仰俯 Pitch (度)", sw.pitchDegrees, 0f, 12f);
            float newYaw = EditorGUILayout.Slider("左右气浪偏航 Yaw (度)", sw.yawDegrees, 0f, 10f);
            float newVert = EditorGUILayout.Slider("垂直震感位移 (米)", sw.verticalBounce, 0f, 2f);
            float newLat = EditorGUILayout.Slider("横向气浪位移 (米)", sw.lateralLurch, 0f, 2f);
            float newSeed = EditorGUILayout.Slider("震荡随机种子", sw.noiseSeed, 0f, 200f);

            AnimationCurve newEnv = EditorGUILayout.CurveField(
                "强度包络曲线（0归正 → 1满压境震荡）", sw.envelopeCurve, new Color(0.98f, 0.82f, 0.28f), new Rect(0f, 0f, 1f, 1.2f), GUILayout.Height(36));

            bool newEditPreview = EditorGUILayout.ToggleLeft("编辑模式实时预览震荡（保存/停止自动归位）", sw.previewInEditMode);

            if (EditorGUI.EndChangeCheck())
            {
                Undo.RecordObject(ctrl, "Edit Camera Bumpy Sway Track");
                sw.targetCamera = newCam;
                sw.startTime = Mathf.Round(s * 100f) * 0.01f;
                sw.endTime = Mathf.Round(end * 100f) * 0.01f;
                sw.overallStrength = newStrength;
                sw.swayFrequency = newSwayFreq;
                sw.bumpFrequency = newBumpFreq;
                sw.potholeIntensity = newPothole;
                sw.rollDegrees = newRoll;
                sw.pitchDegrees = newPitch;
                sw.yawDegrees = newYaw;
                sw.verticalBounce = newVert;
                sw.lateralLurch = newLat;
                sw.noiseSeed = newSeed;
                sw.envelopeCurve = newEnv;
                sw.previewInEditMode = newEditPreview;
                ctrl.previewInEditMode = true;
                ctrl.Evaluate(ctrl.currentTime);
                EditorUtility.SetDirty(ctrl);
                SceneView.RepaintAll();
                EditorApplication.QueuePlayerLoopUpdate();
                repaint?.Invoke();
            }
        }
    }

    private void DrawMeteorDescentPostDetail(BurstSequenceController ctrl, System.Action repaint, bool isGiant)
    {
        var mp = isGiant ? ctrl.giantMeteorDescentPost : ctrl.meteorDescentPost;
        if (mp == null) return;
        if (mp.intensityCurve == null || mp.intensityCurve.length == 0)
        {
            mp.intensityCurve = BurstSequenceController.MeteorDescentPostTrack.CreateDefaultIntensityCurve();
        }
        if (mp.scorchCurve == null || mp.scorchCurve.length == 0)
        {
            mp.scorchCurve = BurstSequenceController.MeteorDescentPostTrack.CreateDefaultScorchCurve();
        }

        using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                Rect badge = GUILayoutUtility.GetRect(8f, 18f, GUILayout.Width(8f));
                if (Event.current.type == EventType.Repaint) EditorGUI.DrawRect(badge, new Color(1.00f, 0.52f, 0.18f));
                EditorGUILayout.LabelField(isGiant ? "当前选中：★ 巨型陨石坠落后处理" : "当前选中：★ 陨石压境后处理（复用 Pass 1 单通道四合一）", EditorStyles.boldLabel);
                GUILayout.FlexibleSpace();

                if (!isGiant && GUILayout.Button("重置 1.55-2.80s 预设", EditorStyles.miniButton, GUILayout.Width(124)))
                {
                    Undo.RecordObject(ctrl, "Reset Meteor Descent Post Preset");
                    mp.ResetToDefault(1.55f, 2.80f);
                    ctrl.previewInEditMode = true;
                    ctrl.Evaluate(ctrl.currentTime);
                    EditorUtility.SetDirty(ctrl);
                    SceneView.RepaintAll();
                    EditorApplication.QueuePlayerLoopUpdate();
                    repaint?.Invoke();
                }
            }

            EditorGUILayout.HelpBox(isGiant ? "切镜后跟随巨型陨石，共用陨石压境的渲染 Pass 和临时 RT。用总体强度包络控制色散、径向模糊和暗角的淡入淡出。" : "完全复用现有 BurstImpactPostProcess Pass 1 与共享临时 RT（区间外零开销、不污染 Volume 资产），同步追踪 YHSmoke 实时屏幕位置叠加：径向速度模糊+色散、高温热浪畸变、末日暗角+灼热过曝、横向电影炫光+胶片颗粒。", MessageType.None);

            DrawMeteorPostFields(ctrl, repaint, mp, isGiant, true);
        }
    }

    private void DrawMeteorPostFields(BurstSequenceController ctrl, System.Action repaint, BurstSequenceController.MeteorDescentPostTrack mp, bool isGiant, bool showTiming)
    {
        EditorGUI.BeginChangeCheck();

        float s = mp.startTime;
        float end = mp.endTime;
        float sliderMax = Mathf.Max(ctrl.totalDuration, end, 0.2f);
        if (showTiming)
        using (new EditorGUILayout.HorizontalScope())
        {
            EditorGUILayout.PrefixLabel("起止时间 (s)");
            s = EditorGUILayout.FloatField(s, GUILayout.Width(48));
            EditorGUILayout.MinMaxSlider(ref s, ref end, 0f, sliderMax);
            end = EditorGUILayout.FloatField(end, GUILayout.Width(48));
        }
        s = Mathf.Clamp(s, 0f, Mathf.Max(0f, sliderMax - 0.05f));
        end = Mathf.Clamp(end, s + 0.05f, Mathf.Max(sliderMax, end));

        bool newEditPreview;
        bool newFollowMeteor;
        using (new EditorGUILayout.HorizontalScope())
        {
            newEditPreview = EditorGUILayout.ToggleLeft("编辑模式实时预览", mp.previewInEditMode, GUILayout.Width(134));
            newFollowMeteor = EditorGUILayout.ToggleLeft(isGiant ? "中心实时追踪巨型陨石位置" : "中心实时追踪 YHSmoke 陨石位置", mp.followMeteorCenter);
        }

        AnimationCurve newIntCurve = EditorGUILayout.CurveField("总体强度包络（模糊 / 热浪 / 暗角 / 颗粒）", mp.intensityCurve, new Color(1.00f, 0.86f, 0.45f), new Rect(0f, 0f, 1f, 1.1f), GUILayout.Height(32));
        AnimationCurve newScorchCurve = EditorGUILayout.CurveField("灼热高潮包络（曝光 / 对比 / 暖浪 / 炫光）", mp.scorchCurve, new Color(1.00f, 0.48f, 0.24f), new Rect(0f, 0f, 1f, 1.1f), GUILayout.Height(32));

        EditorGUILayout.Space(2);
        EditorGUILayout.LabelField("1. 边缘径向速度模糊 + 边缘色散（复用 Pass 1）", EditorStyles.miniBoldLabel);
        float newRadialBlur = EditorGUILayout.Slider("径向速度模糊强度", mp.radialBlurStrength, 0f, 0.16f);
        float newChromSplit = EditorGUILayout.Slider("边缘 RGB 色散强度", mp.chromaticSplit, 0f, 0.04f);
        float newProtectR = EditorGUILayout.Slider("中心清晰保护半径", mp.innerProtectRadius, 0f, 0.6f);
        float newProtectSoft = EditorGUILayout.Slider("保护圈羽化宽度", mp.innerProtectSoftness, 0.05f, 0.8f);

        EditorGUILayout.Space(2);
        EditorGUILayout.LabelField("2. 高温热浪空气畸变（纯 ALU 零贴图）", EditorStyles.miniBoldLabel);
        float newHeatHaze = EditorGUILayout.Slider("热浪扭曲幅度", mp.heatHazeStrength, 0f, 0.03f);
        float newHeatFreq = EditorGUILayout.Slider("热波空间密度", mp.heatWaveFrequency, 4f, 60f);
        float newHeatSpeed = EditorGUILayout.Slider("热流上升速度", mp.heatWaveSpeed, 0f, 25f);
        float newHeatFocus = EditorGUILayout.Slider("热浪聚焦陨石程度 (0全屏→1贴身)", mp.heatLocalFocus, 0f, 1f);

        EditorGUILayout.Space(2);
        EditorGUILayout.LabelField("3. 末日压边暗角 + 灼热过曝/对比（复用 Pass 1）", EditorStyles.miniBoldLabel);
        float newVigStr = EditorGUILayout.Slider("压边暗角强度", mp.vignetteStrength, 0f, 1f);
        float newVigStart = EditorGUILayout.Slider("暗角起始半径", mp.vignetteStart, 0.1f, 0.9f);
        float newVigSoft = EditorGUILayout.Slider("暗角羽化宽度", mp.vignetteSoftness, 0.05f, 1.0f);
        Color newVigCol = EditorGUILayout.ColorField("暗角底色", mp.vignetteColor);
        float newExposure = EditorGUILayout.Slider("灼热曝光过曝增益", mp.exposureBoost, 0f, 2.0f);
        float newContrast = EditorGUILayout.Slider("灼烧对比度收紧", mp.contrastBoost, 0f, 1.0f);
        float newWarmWash = EditorGUILayout.Slider("暖金热浪全屏漫射", mp.warmWashIntensity, 0f, 1.2f);
        float newCoreGlow = EditorGUILayout.Slider("陨石核心散射溢光", mp.coreGlowBoost, 0f, 1.5f);
        Color newWarmCol = EditorGUILayout.ColorField(new GUIContent("热浪/炫光暖金色 (HDR)"), mp.warmWashColor, true, false, true);

        EditorGUILayout.Space(2);
        EditorGUILayout.LabelField("4. 镜头炙热横向炫光 + 高温胶片颗粒", EditorStyles.miniBoldLabel);
        float newFlare = EditorGUILayout.Slider("横向电影炫光强度", mp.anamorphicFlareStrength, 0f, 1.5f);
        float newGrain = EditorGUILayout.Slider("高温暗部胶片颗粒", mp.filmGrainStrength, 0f, 0.12f);

        if (EditorGUI.EndChangeCheck())
        {
            Undo.RecordObject(ctrl, "Edit Meteor Descent Post Track");
            if (showTiming)
            {
                mp.startTime = Mathf.Round(s * 100f) * 0.01f;
                mp.endTime = Mathf.Round(end * 100f) * 0.01f;
            }
            mp.previewInEditMode = newEditPreview;
            mp.followMeteorCenter = newFollowMeteor;
            mp.intensityCurve = newIntCurve;
            mp.scorchCurve = newScorchCurve;
            mp.radialBlurStrength = newRadialBlur;
            mp.chromaticSplit = newChromSplit;
            mp.innerProtectRadius = newProtectR;
            mp.innerProtectSoftness = newProtectSoft;
            mp.heatHazeStrength = newHeatHaze;
            mp.heatWaveFrequency = newHeatFreq;
            mp.heatWaveSpeed = newHeatSpeed;
            mp.heatLocalFocus = newHeatFocus;
            mp.vignetteStrength = newVigStr;
            mp.vignetteStart = newVigStart;
            mp.vignetteSoftness = newVigSoft;
            mp.vignetteColor = newVigCol;
            mp.exposureBoost = newExposure;
            mp.contrastBoost = newContrast;
            mp.warmWashIntensity = newWarmWash;
            mp.coreGlowBoost = newCoreGlow;
            mp.warmWashColor = newWarmCol;
            mp.anamorphicFlareStrength = newFlare;
            mp.filmGrainStrength = newGrain;
            ctrl.previewInEditMode = true;
            ctrl.Evaluate(ctrl.currentTime);
            EditorUtility.SetDirty(ctrl);
            SceneView.RepaintAll();
            EditorApplication.QueuePlayerLoopUpdate();
            repaint?.Invoke();
        }
    }

    private void DrawCameraCutPullbackDetail(BurstSequenceController ctrl, System.Action repaint)
    {
        var cp = ctrl.cameraCutPullback;
        if (cp == null) return;
        if (cp.motionCurve == null || cp.motionCurve.length == 0)
        {
            cp.motionCurve = BurstSequenceController.CameraCutPullbackTrack.CreateDefaultMotionCurve();
        }
        if (cp.fovCurve == null || cp.fovCurve.length == 0)
        {
            cp.fovCurve = BurstSequenceController.CameraCutPullbackTrack.CreateDefaultFovCurve();
        }

        using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                Rect badge = GUILayoutUtility.GetRect(8f, 18f, GUILayout.Width(8f));
                if (Event.current.type == EventType.Repaint) EditorGUI.DrawRect(badge, new Color(0.24f, 0.94f, 0.46f));
                EditorGUILayout.LabelField("当前选中：★ 切场弧线拉镜（硬切仰视 + 后退下沉 + 广角）", EditorStyles.boldLabel);
                GUILayout.FlexibleSpace();

                if (GUILayout.Button("跳至切场帧", EditorStyles.miniButton, GUILayout.Width(72)))
                {
                    ctrl.Pause();
                    ctrl.previewInEditMode = true;
                    ctrl.currentTime = Mathf.Clamp(cp.startTime, 0f, ctrl.totalDuration);
                    ctrl.Evaluate(ctrl.currentTime);
                    SceneView.RepaintAll();
                    EditorApplication.QueuePlayerLoopUpdate();
                    repaint?.Invoke();
                }

                if (GUILayout.Button("猛拽暴退预设", EditorStyles.miniButton, GUILayout.Width(86)))
                {
                    Undo.RecordObject(ctrl, "Apply Whip Yank Camera Cut Preset");
                    cp.ApplyWhipYankPreset(cp.startTime, Mathf.Max(cp.startTime + 0.5f, ctrl.totalDuration));
                    ctrl.RefreshStage2Rain();
                    ctrl.previewInEditMode = true;
                    ctrl.Evaluate(ctrl.currentTime);
                    EditorUtility.SetDirty(ctrl);
                    SceneView.RepaintAll();
                    EditorApplication.QueuePlayerLoopUpdate();
                    repaint?.Invoke();
                }

                if (GUILayout.Button("柔和缓退", EditorStyles.miniButton, GUILayout.Width(64)))
                {
                    Undo.RecordObject(ctrl, "Apply Smooth Camera Cut Preset");
                    cp.ApplySmoothPreset();
                    ctrl.RefreshStage2Rain();
                    ctrl.previewInEditMode = true;
                    ctrl.Evaluate(ctrl.currentTime);
                    EditorUtility.SetDirty(ctrl);
                    SceneView.RepaintAll();
                    EditorApplication.QueuePlayerLoopUpdate();
                    repaint?.Invoke();
                }
            }

            EditorGUILayout.HelpBox("锁定终点时，切镜后先压回目标仰角，再沿弧线收住。前段加速倍率越高，后退和下沉越集中在开头。",MessageType.None);

            EditorGUI.BeginChangeCheck();

            Camera newCam = (Camera)EditorGUILayout.ObjectField("目标相机（留空用主相机）", cp.targetCamera, typeof(Camera), true);

            float s = cp.startTime;
            float end = cp.endTime;
            float sliderMax = Mathf.Max(ctrl.totalDuration, end, 0.2f);
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.PrefixLabel("起止时间 (s)");
                s = EditorGUILayout.FloatField(s, GUILayout.Width(48));
                EditorGUILayout.MinMaxSlider(ref s, ref end, 0f, sliderMax);
                end = EditorGUILayout.FloatField(end, GUILayout.Width(48));
            }
            s = Mathf.Clamp(s, 0f, Mathf.Max(0f, sliderMax - 0.05f));
            end = Mathf.Clamp(end, s + 0.05f, Mathf.Max(sliderMax, end));

            bool newEditPreview;
            bool newHoldAtEnd;
            bool newDrawGizmo;
            using (new EditorGUILayout.HorizontalScope())
            {
                newEditPreview = EditorGUILayout.ToggleLeft("编辑实时预览", cp.previewInEditMode, GUILayout.Width(104));
                newHoldAtEnd = EditorGUILayout.ToggleLeft("结束后保持终点机位", cp.holdAtEnd, GUILayout.Width(136));
                newDrawGizmo = EditorGUILayout.ToggleLeft("Scene 绿弧轨迹", cp.drawSceneArcGizmo);
            }

            EditorGUILayout.Space(2);
            EditorGUILayout.LabelField("1. 切场硬切机位与仰角", EditorStyles.miniBoldLabel);
            bool newInheritPos = EditorGUILayout.ToggleLeft("起点承接 3.05s 震退停驻位置（取消则用原相机位）", cp.inheritRecoilStartPosition);
            Vector3 newStartOffset = EditorGUILayout.Vector3Field("起点局部偏移 (右/上/前)", cp.startOffset);
            bool lockEndPose = EditorGUILayout.ToggleLeft("锁定第二镜终点（世界坐标）",cp.lockEndPose);
            Vector3 endPosition = cp.endPosition, endEuler = cp.endEuler;
            float lift = cp.liftDegrees, pitchSeconds = cp.pitchReturnSeconds, boost = cp.pullbackBoost;
            float newCutPitch = cp.cutPitchDegrees, newEndPitch = cp.endPitchDegrees, newYawOffset = cp.yawOffsetDegrees, newRoll = cp.rollDegrees;
            if (lockEndPose)
            {
                endPosition = EditorGUILayout.Vector3Field("终点位置",endPosition);
                endEuler = EditorGUILayout.Vector3Field("终点旋转 (°)",endEuler);
                lift = EditorGUILayout.Slider("开场额外仰角 (°)",lift,0f,60f);
                pitchSeconds = EditorGUILayout.Slider("仰角回落时间 (秒)",pitchSeconds,0.05f,2f);
            }
            else
            {
                newCutPitch = EditorGUILayout.Slider("切场起始仰俯角 (负=仰视°)",newCutPitch,-65f,35f);
                newEndPitch = EditorGUILayout.Slider("弧线结束仰俯角 (负=仰视°)",newEndPitch,-65f,35f);
                newYawOffset = EditorGUILayout.Slider("水平朝向偏移 Yaw (°)",newYawOffset,-180f,180f);
                newRoll = EditorGUILayout.Slider("镜头侧倾 Roll (°)",newRoll,-25f,25f);
            }

            EditorGUILayout.Space(2);
            EditorGUILayout.LabelField("2. 往后往下弧线位移（绿色贝塞尔轨迹）", EditorStyles.miniBoldLabel);
            float newPullback = cp.pullbackDistance, newDropH = cp.dropHeight, newLatEnd = cp.lateralOffset;
            if (lockEndPose) boost = EditorGUILayout.Slider("前段加速倍率",boost,1f,4f);
            else
            {
                newPullback = EditorGUILayout.Slider("水平后退距离 (m)",newPullback,0f,160f);
                newDropH = EditorGUILayout.Slider("垂直下沉高度 (m)",newDropH,-40f,100f);
                newLatEnd = EditorGUILayout.Slider("终点左右偏移 (m)",newLatEnd,-60f,60f);
            }
            float newArcBias = EditorGUILayout.Slider("弧线下凹弯度 (+先陡降再拉平 / 0直线)", cp.arcDropBias, -1.5f, 1.5f);
            float newArcKnee = EditorGUILayout.Slider("弧线拐点比例 (越小前段下坠越急)", cp.arcKneePosition, 0.08f, 0.92f);
            float newLatBulge = EditorGUILayout.Slider("中段横向外甩弧度 (m)", cp.lateralArcBulge, -40f, 40f);
            AnimationCurve newMotionCurve = EditorGUILayout.CurveField("弧线推进节奏曲线 (位置)", cp.motionCurve, new Color(0.32f, 0.96f, 0.52f), new Rect(0f, 0f, 1f, 1.05f), GUILayout.Height(34));

            EditorGUILayout.Space(2);
            EditorGUILayout.LabelField("3. 猛拽冲击顿挫与广角 FOV 爆开", EditorStyles.miniBoldLabel);
            float newWhipPitch = EditorGUILayout.Slider("瞬间猛拽俯仰顿挫 (°；正下压/负上扬)", cp.whipPitchKick, -20f, 20f);
            float newWhipRoll = EditorGUILayout.Slider("瞬间猛拽侧倾甩头 (°)", cp.whipRollKick, -15f, 15f);
            float newWhipPeak = EditorGUILayout.Slider("猛拽冲量达峰时间 (s；越小越狠)", cp.whipImpulsePeakSec, 0.03f, 0.30f);
            bool newInheritFov = EditorGUILayout.ToggleLeft("起始 FOV 自动承接第一镜", cp.inheritStartFov);
            float newStartFov = cp.startFov;
            using (new EditorGUI.DisabledScope(newInheritFov))
            {
                newStartFov = EditorGUILayout.Slider("手动起始 FOV (°)", cp.startFov, 20f, 125f);
            }
            float newTargetFov = EditorGUILayout.Slider("目标广角 FOV (°)", cp.targetFov, 20f, 135f);
            float newFovOvershoot = EditorGUILayout.Slider("广角爆冲过冲幅度 (°；先冲过头再回稳)", cp.fovOvershoot, -10f, 25f);
            AnimationCurve newFovCurve = EditorGUILayout.CurveField("广角张开节奏曲线 (FOV)", cp.fovCurve, new Color(0.45f, 0.88f, 1.00f), new Rect(0f, 0f, 1f, 1.05f), GUILayout.Height(32));
            float newSwayMul = EditorGUILayout.Slider("切场后震动叠加倍率 (0纯平滑)", cp.swayMultiplier, 0f, 1.5f);

            if (EditorGUI.EndChangeCheck())
            {
                Undo.RecordObject(ctrl, "Edit Camera Cut Pullback Track");
                cp.targetCamera = newCam;
                cp.startTime = Mathf.Round(s * 100f) * 0.01f;
                cp.endTime = Mathf.Round(end * 100f) * 0.01f;
                cp.previewInEditMode = newEditPreview;
                cp.holdAtEnd = newHoldAtEnd;
                cp.drawSceneArcGizmo = newDrawGizmo;
                cp.inheritRecoilStartPosition = newInheritPos;
                cp.startOffset = newStartOffset;
                cp.lockEndPose = lockEndPose;
                cp.endPosition = endPosition;
                cp.endEuler = endEuler;
                cp.liftDegrees = lift;
                cp.pitchReturnSeconds = pitchSeconds;
                cp.pullbackBoost = boost;
                cp.cutPitchDegrees = newCutPitch;
                cp.endPitchDegrees = newEndPitch;
                cp.yawOffsetDegrees = newYawOffset;
                cp.rollDegrees = newRoll;
                cp.pullbackDistance = newPullback;
                cp.dropHeight = newDropH;
                cp.lateralOffset = newLatEnd;
                cp.arcDropBias = newArcBias;
                cp.arcKneePosition = newArcKnee;
                cp.lateralArcBulge = newLatBulge;
                cp.motionCurve = newMotionCurve;
                cp.whipPitchKick = newWhipPitch;
                cp.whipRollKick = newWhipRoll;
                cp.whipImpulsePeakSec = newWhipPeak;
                cp.inheritStartFov = newInheritFov;
                cp.startFov = newStartFov;
                cp.targetFov = newTargetFov;
                cp.fovOvershoot = newFovOvershoot;
                cp.fovCurve = newFovCurve;
                cp.swayMultiplier = newSwayMul;
                ctrl.RefreshStage2Rain();
                ctrl.previewInEditMode = true;
                ctrl.Evaluate(ctrl.currentTime);
                EditorUtility.SetDirty(ctrl);
                SceneView.RepaintAll();
                EditorApplication.QueuePlayerLoopUpdate();
                repaint?.Invoke();
            }
        }
    }

    private static void AttachMeteorRockToRoot(BurstSequenceController ctrl, System.Action repaint)
    {
        if (ctrl.yhSmokeTrack == null) ctrl.yhSmokeTrack = new BurstSequenceController.YHSmokeTrack();
        var yh = ctrl.yhSmokeTrack;
        var me = ctrl.meteorEmergence;

        // 先还原快照再装配子物体，避免在预览位移态下挂错层级
        ctrl.RestoreYHSmoke();

        Transform targetRoot = ctrl.ResolveYHSmokeRoot();
        if (targetRoot != null && yh.targetRoot == null)
        {
            Undo.RecordObject(ctrl, "Bind YHSmoke To YHSmoke Track");
            yh.targetRoot = targetRoot;
        }

        if (targetRoot == null)
        {
            EditorUtility.DisplayDialog("未找到陨石总节点", "场景中未找到 YHSmoke，请先手动拖入 YHSmoke 总节点。", "好");
            return;
        }

        // 若子物体里已有 MeteorRock，则直接复用并刷新材质
        Transform existing = targetRoot.Find("MeteorRock");
        if (existing == null)
        {
            const string modelPath = "Assets/0YZLibrary/Models/陨石.fbx";
            const string matPath = "Assets/0YZLibrary/Materials/Rock.mat";
            GameObject fbxPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(modelPath);
            Material rockMat = AssetDatabase.LoadAssetAtPath<Material>(matPath);

            if (fbxPrefab == null)
            {
                EditorUtility.DisplayDialog("未找到陨石模型", $"未找到模型文件：{modelPath}", "好");
                return;
            }

            GameObject inst = (GameObject)PrefabUtility.InstantiatePrefab(fbxPrefab, targetRoot);
            if (inst == null)
            {
                inst = Object.Instantiate(fbxPrefab, targetRoot);
            }
            inst.name = "MeteorRock";
            inst.transform.localPosition = Vector3.zero;
            inst.transform.localRotation = Quaternion.identity;

            // 按模型 Mesh 局部包围盒自适应缩放到直径约 3.2m，完美贴合 MeteorBowShock (outerRadius=2.65m) 激波罩内部（不受父节点显隐影响）
            MeshFilter[] meshFilters = inst.GetComponentsInChildren<MeshFilter>(true);
            Renderer[] renderers = inst.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                if (rockMat != null)
                {
                    renderers[i].sharedMaterial = rockMat;
                }
            }

            float maxAxis = 0f;
            for (int i = 0; i < meshFilters.Length; i++)
            {
                if (meshFilters[i] != null && meshFilters[i].sharedMesh != null)
                {
                    Vector3 sz = meshFilters[i].sharedMesh.bounds.size;
                    Vector3 ls = meshFilters[i].transform.localScale;
                    maxAxis = Mathf.Max(maxAxis, Mathf.Abs(sz.x * ls.x), Mathf.Abs(sz.y * ls.y), Mathf.Abs(sz.z * ls.z));
                }
            }

            if (maxAxis > 0.001f)
            {
                float targetDiameter = 3.2f;
                float scaleFactor = targetDiameter / maxAxis;
                inst.transform.localScale = Vector3.one * scaleFactor;
            }

            Undo.RegisterCreatedObjectUndo(inst, "Attach MeteorRock To YHSmoke");
            existing = inst.transform;
        }

        Undo.RecordObject(ctrl, "Bind MeteorRock Visual");
        yh.targetRoot = targetRoot;
        yh.rockVisual = existing;
        if (me != null)
        {
            me.meteorRoot = targetRoot;
            me.rockVisual = existing;
        }
        if (ctrl.totalDuration < yh.endTime)
        {
            ctrl.totalDuration = yh.endTime;
        }
        ctrl.Evaluate(ctrl.currentTime);
        EditorUtility.SetDirty(ctrl);
        SceneView.RepaintAll();
        EditorApplication.QueuePlayerLoopUpdate();
        repaint?.Invoke();
    }

    private void BeginClipDrag(BurstSequenceController ctrl, int trackIndex, DragMode mode, float mouseX)
    {
        Undo.RecordObject(ctrl, "Drag Burst Track Clip");
        dragMode = mode;
        draggingTrack = trackIndex;
        dragStartMouseX = mouseX;
        if (trackIndex == SpaceCollapseTrackIndex)
        {
            dragOrigStart = ctrl.spaceCollapsePost.startTime;
            dragOrigEnd = ctrl.spaceCollapsePost.endTime;
        }
        else if (trackIndex == ImpactTrackIndex)
        {
            dragOrigStart = ctrl.impactPost.startTime;
            dragOrigEnd = ctrl.impactPost.endTime;
        }
        else if (trackIndex == BlackHoleTrackIndex)
        {
            dragOrigStart = ctrl.blackHolePost.startTime;
            dragOrigEnd = ctrl.blackHolePost.endTime;
        }
        else if (trackIndex == CameraRecoilTrackIndex)
        {
            dragOrigStart = ctrl.cameraRecoil.startTime;
            dragOrigEnd = ctrl.cameraRecoil.endTime;
        }
        else if (trackIndex == MeteorEmergenceTrackIndex)
        {
            dragOrigStart = ctrl.meteorEmergence.startTime;
            dragOrigEnd = ctrl.meteorEmergence.endTime;
        }
        else if (trackIndex == YHSmokeTrackIndex)
        {
            dragOrigStart = ctrl.yhSmokeTrack.startTime;
            dragOrigEnd = ctrl.yhSmokeTrack.endTime;
        }
        else if (trackIndex == MeteorSwarmTrackIndex)
        {
            dragOrigStart = ctrl.meteorSwarm.startTime;
            dragOrigEnd = ctrl.meteorSwarm.endTime;
        }
        else if (trackIndex == GiantMeteorTrackIndex)
        {
            dragOrigStart = ctrl.giantMeteor.startTime;
            dragOrigEnd = ctrl.giantMeteor.endTime;
        }
        else if (trackIndex == CameraBumpySwayTrackIndex)
        {
            dragOrigStart = ctrl.cameraBumpySway.startTime;
            dragOrigEnd = ctrl.cameraBumpySway.endTime;
        }
        else if (trackIndex == MeteorDescentPostTrackIndex || trackIndex == GiantMeteorDescentPostTrackIndex)
        {
            var post = trackIndex == GiantMeteorDescentPostTrackIndex ? ctrl.giantMeteorDescentPost : ctrl.meteorDescentPost;
            dragOrigStart = post.startTime;
            dragOrigEnd = post.endTime;
        }
        else if (trackIndex == Stage3MeteorTrackIndex)
        {
            dragOrigStart = ctrl.giantMeteor.stage3StartTime;
            dragOrigEnd = Mathf.Max(ctrl.giantMeteor.stage3EndTime, dragOrigStart + 0.05f);
        }
        else if (trackIndex == Stage2ImpactTrackIndex)
        {
            ctrl.GetStage2ImpactRange(out dragOrigStart,out dragOrigEnd);
        }
        else if (trackIndex == Stage2RainTrackIndex)
        {
            ctrl.GetStage2RainRange(out dragOrigStart,out dragOrigEnd);
        }
        else if (trackIndex == CameraCutPullbackTrackIndex)
        {
            dragOrigStart = ctrl.cameraCutPullback.startTime;
            dragOrigEnd = ctrl.cameraCutPullback.endTime;
        }
        else
        {
            dragOrigStart = ctrl.tracks[trackIndex].startTime;
            dragOrigEnd = ctrl.tracks[trackIndex].endTime;
        }
    }

    private static void ScrubPlayhead(BurstSequenceController ctrl, float mouseX, Rect timelineArea, float totalDur)
    {
        float t = Mathf.Clamp01((mouseX - timelineArea.x) / Mathf.Max(timelineArea.width, 1f)) * totalDur;
        ctrl.Pause();
        ctrl.previewInEditMode = true;
        ctrl.currentTime = Mathf.Round(t * 100f) * 0.01f;
        ctrl.Evaluate(ctrl.currentTime);
        SceneView.RepaintAll();
        EditorApplication.QueuePlayerLoopUpdate();
    }

    private static void DrawTimeRulerTicks(Rect rulerRect, Rect fullArea, float totalDur, float pxPerSec)
    {
        float majorStep = totalDur > 4f ? 1.0f : 0.5f;
        float minorStep = majorStep * 0.2f;

        for (float t = 0f; t <= totalDur + 0.001f; t += minorStep)
        {
            float x = rulerRect.x + t * pxPerSec;
            bool isMajor = Mathf.Abs(t - Mathf.Round(t / majorStep) * majorStep) < 0.005f;
            if (isMajor)
            {
                EditorGUI.DrawRect(new Rect(x, fullArea.y, 1f, fullArea.height), new Color(1f, 1f, 1f, 0.12f));
                GUI.Label(new Rect(x + 2f, rulerRect.y + 3f, 36f, 16f), $"{t:0.0}s", EditorStyles.miniLabel);
            }
            else
            {
                EditorGUI.DrawRect(new Rect(x, rulerRect.yMax - 5f, 1f, 5f), new Color(1f, 1f, 1f, 0.20f));
            }
        }
    }

    private void DrawMiniCurve(Rect clipRect, AnimationCurve curve, Color col)
    {
        if (curve == null || clipRect.width < 12f) return;

        float maxY = 1.05f;
        for (int k = 0; k < curve.length; k++)
        {
            if (curve[k].value > maxY) maxY = curve[k].value;
        }

        int n = curvePoints.Length;
        for (int i = 0; i < n; i++)
        {
            float u = i / (float)(n - 1);
            float v = Mathf.Clamp01(curve.Evaluate(u) / maxY);
            curvePoints[i] = new Vector3(
                clipRect.x + 2f + u * (clipRect.width - 4f),
                clipRect.yMax - 2f - v * (clipRect.height - 4f),
                0f
            );
        }

        Color prev = Handles.color;
        Handles.color = col;
        Handles.DrawAAPolyLine(1.8f, curvePoints);
        Handles.color = prev;
    }

    private static float SnapTime(float val, float step)
    {
        return Mathf.Round(val / step) * step;
    }

    private static bool IsTrackSolo(BurstSequenceController ctrl, int idx)
    {
        if (!ctrl.tracks[idx].enabled) return false;
        for (int i = 0; i < ctrl.tracks.Count; i++)
        {
            if (i != idx && ctrl.tracks[i].enabled) return false;
        }
        return ctrl.tracks.Count > 1;
    }

    private static void ToggleSolo(BurstSequenceController ctrl, int idx, bool currentlySolo)
    {
        for (int i = 0; i < ctrl.tracks.Count; i++)
        {
            ctrl.tracks[i].enabled = currentlySolo || (i == idx);
        }
    }

    private static string GetShortTrackName(BurstSequenceController.LayerTrack track)
    {
        switch (track.kind)
        {
            case BurstSequenceController.LayerKind.ChargeFlash:             return "中心闪光";
            case BurstSequenceController.LayerKind.BurstImplosionParticles: return "白色流光吸入";
            case BurstSequenceController.LayerKind.BurstRedSquareParticles: return "红方片碎粉";
            case BurstSequenceController.LayerKind.BurstEnergyCrackles:     return "暴乱杂线";
            case BurstSequenceController.LayerKind.HollowStarImplosion:     return "镂空星芒";
            case BurstSequenceController.LayerKind.BurstLightBeams:         return "放射光束";
            case BurstSequenceController.LayerKind.BurstShockwaveRing:      return "冲击波圆环";
            case BurstSequenceController.LayerKind.OuterPurpleMist:         return "全屏紫雾";
            case BurstSequenceController.LayerKind.BurstBlackVoidBlast:     return "黑球空洞爆炸";
            case BurstSequenceController.LayerKind.BurstChromaticStreaks:   return "径向彩色条纹";
            case BurstSequenceController.LayerKind.VortexSuctionFog:        return "洋红吸入旋涡雾";
            default: return string.IsNullOrEmpty(track.label) ? track.kind.ToString() : track.label;
        }
    }

    private static Color GetTrackColor(BurstSequenceController.LayerKind kind)
    {
        switch (kind)
        {
            case BurstSequenceController.LayerKind.ChargeFlash:             return new Color(0.55f, 0.85f, 1.00f);
            case BurstSequenceController.LayerKind.BurstImplosionParticles: return new Color(1.00f, 0.72f, 0.88f);
            case BurstSequenceController.LayerKind.BurstRedSquareParticles: return new Color(0.95f, 0.25f, 0.36f);
            case BurstSequenceController.LayerKind.BurstEnergyCrackles:     return new Color(1.00f, 0.38f, 0.62f);
            case BurstSequenceController.LayerKind.HollowStarImplosion:     return new Color(0.84f, 0.66f, 1.00f);
            case BurstSequenceController.LayerKind.BurstLightBeams:         return new Color(0.58f, 0.45f, 1.00f);
            case BurstSequenceController.LayerKind.BurstShockwaveRing:      return new Color(0.45f, 0.92f, 0.95f);
            case BurstSequenceController.LayerKind.OuterPurpleMist:         return new Color(0.86f, 0.28f, 0.82f);
            case BurstSequenceController.LayerKind.BurstBlackVoidBlast:     return new Color(0.54f, 0.30f, 0.90f);
            case BurstSequenceController.LayerKind.BurstChromaticStreaks:   return new Color(0.92f, 0.82f, 0.24f);
            case BurstSequenceController.LayerKind.VortexSuctionFog:        return new Color(0.96f, 0.24f, 0.68f);
            default: return Color.gray;
        }
    }
}

[CustomEditor(typeof(BurstSequenceController))]
public sealed class BurstSequenceControllerEditor : Editor
{
    private readonly BurstTimelineGUI timelineGui = new BurstTimelineGUI();

    public override void OnInspectorGUI()
    {
        var ctrl = (BurstSequenceController)target;
        timelineGui.Draw(ctrl, isStandaloneWindow: false, repaintCallback: Repaint);

        if (timelineGui.ShowRawInspector)
        {
            EditorGUILayout.Space(4);
            DrawDefaultInspector();
        }

        if (ctrl.IsPlayingNow)
        {
            Repaint();
        }
    }

    private void OnSceneGUI()
    {
        var ctrl = (BurstSequenceController)target;
        if (ctrl == null || ctrl.cameraCutPullback == null) return;
        var cp = ctrl.cameraCutPullback;
        if (!cp.enabled || !cp.drawSceneArcGizmo) return;

        if (!ctrl.TryGetCutPullbackControlPoints(
                out _,
                out Vector3 p0,
                out Vector3 p1,
                out Vector3 p2,
                out _,
                out _,
                out _))
        {
            return;
        }

        const int segs = 32;
        Vector3[] pts = new Vector3[segs + 1];
        for (int i = 0; i <= segs; i++)
        {
            float s = i / (float)segs;
            pts[i] = BurstSequenceController.EvaluateQuadraticBezier(p0, p1, p2, s);
        }

        Color prevCol = Handles.color;

        // 辅助控制线（虚线显示贝塞尔切线引导）
        Handles.color = new Color(0.35f, 0.95f, 0.55f, 0.35f);
        Handles.DrawDottedLine(p0, p1, 3f);
        Handles.DrawDottedLine(p1, p2, 3f);

        // 主绿色弧线轨迹
        Handles.color = new Color(0.20f, 0.98f, 0.45f, 0.95f);
        Handles.DrawAAPolyLine(3.2f, pts);

        // 等时间间隔速度刻度点（前段疏=猛拽爆发快，后段密=惯性慢漂，一眼看出加速度分布）
        const int timeDots = 12;
        Handles.color = new Color(0.75f, 1.00f, 0.82f, 0.80f);
        for (int i = 1; i < timeDots; i++)
        {
            float uDot = i / (float)timeDots;
            float sDot = cp.MotionAt(uDot);
            Vector3 dPos = BurstSequenceController.EvaluateQuadraticBezier(p0, p1, p2, sDot);
            Handles.SphereHandleCap(0, dPos, Quaternion.identity, HandleUtility.GetHandleSize(dPos) * 0.045f, EventType.Repaint);
        }

        // 起止点与控制点球标
        float s0 = HandleUtility.GetHandleSize(p0) * 0.12f;
        float s1 = HandleUtility.GetHandleSize(p1) * 0.08f;
        float s2 = HandleUtility.GetHandleSize(p2) * 0.12f;
        Handles.SphereHandleCap(0, p0, Quaternion.identity, s0, EventType.Repaint);
        Handles.color = new Color(1.00f, 0.85f, 0.25f, 0.85f);
        Handles.SphereHandleCap(0, p1, Quaternion.identity, s1, EventType.Repaint);
        Handles.color = new Color(0.25f, 0.85f, 1.00f, 0.95f);
        Handles.SphereHandleCap(0, p2, Quaternion.identity, s2, EventType.Repaint);

        // 若当前播放头处于切场段，标出当前相机在弧线上的实时位置
        if (ctrl.currentTime >= cp.startTime)
        {
            float span = Mathf.Max(cp.endTime - cp.startTime, 0.0001f);
            float u = Mathf.Clamp01((ctrl.currentTime - cp.startTime) / span);
            float moveS = cp.MotionAt(u);
            Vector3 curPos = BurstSequenceController.EvaluateQuadraticBezier(p0, p1, p2, moveS);
            Handles.color = new Color(1.00f, 0.35f, 0.42f, 1.0f);
            Handles.SphereHandleCap(0, curPos, Quaternion.identity, HandleUtility.GetHandleSize(curPos) * 0.16f, EventType.Repaint);
        }

        Handles.color = prevCol;
    }
}

/// <summary>
/// 独立可停靠宽屏时间轴窗口（Window -> 0YZLibrary -> Burst Sequence Timeline）。
/// </summary>
public sealed class BurstSequenceTimelineWindow : EditorWindow
{
    private BurstSequenceController targetController;
    private readonly BurstTimelineGUI timelineGui = new BurstTimelineGUI();
    private Vector2 scrollPos;

    [MenuItem("Window/0YZLibrary/Burst Sequence Timeline %#&b")]
    public static void OpenMenu() => Open(ResolveController());

    internal static BurstSequenceController ResolveController()
    {
        var selected = Selection.activeGameObject;
        var ctrl = selected != null ? selected.GetComponentInParent<BurstSequenceController>() : null;
        if (ctrl != null) return ctrl;
        foreach (var window in Resources.FindObjectsOfTypeAll<BurstSequenceTimelineWindow>())
            if (window.targetController != null) return window.targetController;
        return FindObjectOfType<BurstSequenceController>();
    }

    public static void Open(BurstSequenceController ctrl)
    {
        var win = GetWindow<BurstSequenceTimelineWindow>("Burst Timeline");
        win.minSize = new Vector2(560f, 320f);
        win.targetController = ctrl;
        win.Show();
        win.Focus();
    }

    private void OnSelectionChange()
    {
        TryAutoSelectController();
        Repaint();
    }

    private void Update()
    {
        if (targetController != null && targetController.IsPlayingNow)
        {
            Repaint();
        }
    }

    private void TryAutoSelectController()
    {
        if (Selection.activeGameObject != null)
        {
            var c = Selection.activeGameObject.GetComponentInParent<BurstSequenceController>();
            if (c != null) targetController = c;
        }
    }

    private void OnGUI()
    {
        using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
        {
            targetController = (BurstSequenceController)EditorGUILayout.ObjectField(
                "当前控制物体", targetController, typeof(BurstSequenceController), true, GUILayout.Width(320));
            GUILayout.FlexibleSpace();
            GUILayout.Label("提示：拖色块平移 | 拖左右边调起止 | 按住 Shift 按 0.05s 对齐", EditorStyles.miniLabel);
        }

        if (targetController == null)
        {
            EditorGUILayout.HelpBox("请在 Hierarchy 中选中挂有 BurstSequenceController 的爆发父节点，或将其拖入上方槽位。", MessageType.Info);
            return;
        }

        using (var sv = new EditorGUILayout.ScrollViewScope(scrollPos))
        {
            scrollPos = sv.scrollPosition;
            timelineGui.Draw(targetController, isStandaloneWindow: true, repaintCallback: Repaint);
        }

        if (targetController.IsPlayingNow)
        {
            Repaint();
        }
    }
}
#endif
