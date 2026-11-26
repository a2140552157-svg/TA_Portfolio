#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;

/// <summary>
/// 可视化多轨时间轴交互组件：同时服务于 Inspector 面板与独立宽屏 Dock 窗口。
/// 支持鼠标拖拽标尺、整体平移色块、拉动左右手柄调起止时间、实时曲线预览与 0.25x 慢放。
/// </summary>
internal sealed class BurstTimelineGUI
{
    private enum DragMode { None, Playhead, MoveClip, ResizeLeft, ResizeRight }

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

    public void Draw(BurstSequenceController ctrl, bool isStandaloneWindow, System.Action repaintCallback)
    {
        if (ctrl == null) return;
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

        selectedTrack = Mathf.Clamp(selectedTrack, 0, ctrl.tracks.Count - 1);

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
            // 第一行：播放 / 重播 / 速度档位 / 独立大窗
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

                DrawSpeedButton(ctrl, "0.25x", 0.25f);
                DrawSpeedButton(ctrl, "0.5x", 0.5f);
                DrawSpeedButton(ctrl, "1x", 1.0f);

                GUILayout.FlexibleSpace();

                if (!isStandaloneWindow && GUILayout.Button("⤢ 独立宽屏窗口", GUILayout.Height(26), GUILayout.Width(104)))
                {
                    BurstSequenceTimelineWindow.Open(ctrl);
                }
            }

            EditorGUILayout.Space(3);

            // 第二行：总时长 / 当前秒数 / 循环 / 自动绑定 / 重置节奏
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUI.BeginChangeCheck();
                EditorGUIUtility.labelWidth = 46f;
                float newTotal = EditorGUILayout.FloatField("总时长", ctrl.totalDuration, GUILayout.Width(96));
                EditorGUIUtility.labelWidth = 34f;
                bool newLoop = EditorGUILayout.Toggle("循环", ctrl.loop, GUILayout.Width(54));
                EditorGUIUtility.labelWidth = 0f;

                if (EditorGUI.EndChangeCheck())
                {
                    Undo.RecordObject(ctrl, "Edit Burst Playback");
                    ctrl.totalDuration = Mathf.Max(0.2f, newTotal);
                    ctrl.currentTime = Mathf.Clamp(ctrl.currentTime, 0f, ctrl.totalDuration);
                    ctrl.loop = newLoop;
                    ctrl.Evaluate(ctrl.currentTime);
                    EditorUtility.SetDirty(ctrl);
                    SceneView.RepaintAll();
                }

                GUILayout.Label($"{ctrl.currentTime:0.00}s / {ctrl.totalDuration:0.00}s", EditorStyles.miniBoldLabel, GUILayout.Width(86));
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
        }
    }

    private static void DrawSpeedButton(BurstSequenceController ctrl, string text, float speed)
    {
        bool active = Mathf.Approximately(ctrl.playbackSpeed, speed);
        Color prev = GUI.backgroundColor;
        if (active) GUI.backgroundColor = new Color(0.55f, 0.78f, 1f);
        if (GUILayout.Button(text, GUILayout.Height(26), GUILayout.Width(42)))
        {
            Undo.RecordObject(ctrl, "Set Burst Speed");
            ctrl.playbackSpeed = speed;
            EditorUtility.SetDirty(ctrl);
        }
        GUI.backgroundColor = prev;
    }

    private void DrawVisualTimeline(BurstSequenceController ctrl, bool isStandaloneWindow, System.Action repaint)
    {
        int count = ctrl.tracks.Count;
        float totalH = RulerHeight + count * RowHeight + 4f;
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
                else if (draggingTrack >= 0 && draggingTrack < ctrl.tracks.Count)
                {
                    var tr = ctrl.tracks[draggingTrack];
                    float deltaSec = (e.mousePosition.x - dragStartMouseX) / pxPerSec;
                    float snap = e.shift ? 0.05f : 0.01f;

                    if (dragMode == DragMode.MoveClip)
                    {
                        float len = dragOrigEnd - dragOrigStart;
                        float s = Mathf.Clamp(SnapTime(dragOrigStart + deltaSec, snap), 0f, Mathf.Max(0f, totalDur - len));
                        tr.startTime = s;
                        tr.endTime = Mathf.Min(totalDur, s + len);
                    }
                    else if (dragMode == DragMode.ResizeLeft)
                    {
                        tr.startTime = Mathf.Clamp(SnapTime(dragOrigStart + deltaSec, snap), 0f, tr.endTime - 0.04f);
                    }
                    else if (dragMode == DragMode.ResizeRight)
                    {
                        tr.endTime = Mathf.Clamp(SnapTime(dragOrigEnd + deltaSec, snap), tr.startTime + 0.04f, totalDur);
                    }

                    ctrl.previewInEditMode = true;
                    ctrl.Evaluate(ctrl.currentTime);
                    EditorUtility.SetDirty(ctrl);
                    SceneView.RepaintAll();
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

        // 5. 贯穿全部轨道的红色播放头竖线（Playhead）
        if (e.type == EventType.Repaint)
        {
            float playX = timelineArea.x + Mathf.Clamp(ctrl.currentTime, 0f, totalDur) * pxPerSec;
            EditorGUI.DrawRect(new Rect(playX - 1f, outerRect.y, 2f, outerRect.height), new Color(1f, 0.28f, 0.35f, 0.95f));
            EditorGUI.DrawRect(new Rect(playX - 5f, outerRect.y, 10f, 8f), new Color(1f, 0.32f, 0.38f, 1f));
        }
    }

    private void DrawSelectedTrackDetail(BurstSequenceController ctrl, System.Action repaint)
    {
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

            // 双端范围滑条 + 精确数字框
            float s = track.startTime;
            float end = track.endTime;
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.PrefixLabel("起止时间 (s)");
                s = EditorGUILayout.FloatField(s, GUILayout.Width(48));
                EditorGUILayout.MinMaxSlider(ref s, ref end, 0f, ctrl.totalDuration);
                end = EditorGUILayout.FloatField(end, GUILayout.Width(48));
            }
            s = Mathf.Clamp(s, 0f, Mathf.Max(0f, ctrl.totalDuration - 0.04f));
            end = Mathf.Clamp(end, s + 0.04f, ctrl.totalDuration);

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

    private void BeginClipDrag(BurstSequenceController ctrl, int trackIndex, DragMode mode, float mouseX)
    {
        Undo.RecordObject(ctrl, "Drag Burst Track Clip");
        dragMode = mode;
        draggingTrack = trackIndex;
        dragStartMouseX = mouseX;
        dragOrigStart = ctrl.tracks[trackIndex].startTime;
        dragOrigEnd = ctrl.tracks[trackIndex].endTime;
    }

    private static void ScrubPlayhead(BurstSequenceController ctrl, float mouseX, Rect timelineArea, float totalDur)
    {
        float t = Mathf.Clamp01((mouseX - timelineArea.x) / Mathf.Max(timelineArea.width, 1f)) * totalDur;
        ctrl.Pause();
        ctrl.previewInEditMode = true;
        ctrl.currentTime = Mathf.Round(t * 100f) * 0.01f;
        ctrl.Evaluate(ctrl.currentTime);
        SceneView.RepaintAll();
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
}

/// <summary>
/// 独立可停靠宽屏时间轴窗口（Window -> 0YZLibrary -> Burst Sequence Timeline）。
/// </summary>
public sealed class BurstSequenceTimelineWindow : EditorWindow
{
    private BurstSequenceController targetController;
    private readonly BurstTimelineGUI timelineGui = new BurstTimelineGUI();
    private Vector2 scrollPos;

    [MenuItem("Window/0YZLibrary/Burst Sequence Timeline")]
    public static void OpenMenu()
    {
        var win = GetWindow<BurstSequenceTimelineWindow>("Burst Timeline");
        win.minSize = new Vector2(560f, 320f);
        win.TryAutoSelectController();
        win.Show();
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
