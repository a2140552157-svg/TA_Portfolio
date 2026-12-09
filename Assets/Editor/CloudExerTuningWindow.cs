#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

public sealed class CloudExerTuningWindow : EditorWindow
{
    private const string MenuPath = "Tools/体积云调参";
    private const string FeatureName = "CloudExerRendererFeatureV3";
    private const string SearchName = "CloudExerTuningSearch";
    private const int CommonTab = 0, Storm = 2;
    private static readonly int[] StormTabIndices = new[] {CommonTab, 1, 3, 2, 5};
    private static readonly string[] StormTabs = {"常用", "形态", "运动", "光效", "画质与性能"};
    private static readonly GUIContent[] StormCoordinateLabels = {new GUIContent("X"), new GUIContent("Z")};
    private static readonly string[] Tabs = {"常用", "云形", "光照", "风场", "云影", "性能", "资源"};
    private static readonly string[] ScopePaths = {"settings", null, "superstorm"}; // 保留已保存的分组编号
    private static readonly string[] ScopeNames = {"普通云", null, "超级风暴"};
    private static readonly string[][] CommonFields =
    {
        new[] {"coverage", "density", "bottomCloudHeight", "topCloudHeight", "cloudTypeModifier", "windSpeed", "exposure", "cloudShadowStrength", "downsampling", "primarySteps"},
        Array.Empty<string>()
    };
    private static readonly (string Heading, string[] Fields)[] StormQuickGroups =
    {
        ("位置与规模", new[] {"enabled", "centerXZ", "radius", "blendFactor", "useBreachBlendFactor", "breachBlendFactor"}),
        ("风暴轮廓", new[] {"coverageOffset", "eyeRadiusRatio", "spiralArmContrast", "outerCloudAmount", "outerSkirtSpread"}),
        ("运动与光效", new[] {"rotationSpeed", "inwardFlowSpeed", "glowIntensity", "lightningEnabled"})
    };

    private static readonly Dictionary<string, (string Label, string Tip)> StormControls = new Dictionary<string, (string, string)>
    {
        {"enabled", ("启用风暴", "控制超级风暴效果。")},
        {"centerXZ", ("中心坐标（米）", "世界空间 X 和 Z。场景中的风暴控制器启用覆盖时，以控制器位置为准。")},
        {"radius", ("外半径（米）", "值越大，风暴主体的水平范围越大。场景控制器可以覆盖此值。")},
        {"blendFactor", ("成型度（爆炸前）", "未炸开/爆炸前的风暴成型度（0 晴空 → 1 完整风暴），可放心调高让紫旋涡更厚重。")},
        {"useBreachBlendFactor", ("爆炸后独立成型度", "开启后破云开洞期间自动平滑切到下方「成型度（爆炸后）」。")},
        {"breachBlendFactor", ("成型度（爆炸后）", "爆炸破云期间使用的风暴成型度，可单独调低让破云云洞更通透。拖时间轴与播放模式实时生效。")},
        {"coverageOffset", ("风暴云覆盖率", "独立调节超级风暴自身云量覆盖率（0 为默认，正值更浓密、负值更稀疏），与普通云覆盖率完全解耦。")},
        {"eyeRadiusRatio", ("涡眼大小", "涡眼半径占风暴外半径的比例。值越大，中心凹碗范围越宽。")},
        {"funnelDroop", ("漏斗下垂（米）", "值越大，风暴中心附近的云底下垂越深。")},
        {"anvilStrength", ("砧状云强度", "")},
        {"bottomRaggedness", ("云底卷须", "")},
        {"spiralArmContrast", ("旋臂对比度", "值越大，云带与带间缝隙的对比越强。")},
        {"outerCloudAmount", ("外缘云量", "")},
        {"outerSkirtAmount", ("最外圈云絮", "")},
        {"outerSkirtSpread", ("云裙外扩", "")},
        {"surroundingCloudRotation", ("周围云跟转强度", "")},
        {"surroundingCloudRadius", ("周围云跟转范围", "")},
        {"rotationSpeed", ("整体旋转速度", "绝对值越大，旋转越快。负值反向，0 停止整体旋转。")},
        {"inwardFlowSpeed", ("向心流速（米/秒）", "")},
        {"upwardConvection", ("上升翻滚速度", "")},
        {"ringSkewStrength", ("环间剪切", "")},
        {"minPrimarySteps", ("最少主采样步数", "0 沿用普通云的设置。增加步数可以改善云体细节，也会增加 GPU 开销。")},
        {"maxDownsampling", ("最大降采样倍数", "0 沿用普通云的设置。1 为全分辨率，倍数增大时云的渲染分辨率下降。")},
        {"smoothRingBlending", ("环间平滑混合", "")},
        {"enableMotionVectors", ("旋涡运动重投影", "")},
        {"attenuationBoost", ("风暴内部压暗", "")},
        {"glowIntensity", ("核心发光强度", "值越大，涡眼附近的内发光越亮。")},
        {"breachLightEnabled", ("启用破云洞心虚拟灯", "破云开洞期在洞心放置定向自阴影虚拟点光源，从内部点亮四周 4 圈云壁与炽金卷边。")},
        {"breachLightIntensity", ("破云虚拟灯总强度", "仅破云期生效，控制四周云壁被洞心照亮的整体强度。")},
        {"breachLightRadiusRatio", ("破云灯照射半径", "相对风暴半径的照射范围，越大越能照透外圈云浪。")},
        {"breachLightHeight01", ("破云灯云层高度", "0 为云底、1 为云顶，约 0.35~0.50 可同时打亮低层与深处云台。")},
        {"breachLightOffsetXZ", ("破云灯水平偏移", "默认 (0,0) 正对洞心陨石；偏移可做出偏心强光效果。")},
        {"breachRimIntensity", ("迎光炽金卷边强度", "面向洞心的云卷边爆发的亮金镶边强度。")},
        {"breachInnerScatter", ("内壁通透散射强度", "暖橙光透进云壁内部的多重散射通透感。")},
        {"breachLightShadowDensity", ("朝心自阴影厚度", "越大则背光云肚越深沉、亮金边缘对比越立体。")},
        {"useBreachLightPalette", ("使用破云专属橙红配色", "开启后破云期直接使用下方 3 个颜色选择器控制橙红云壁、炽金卷边与深焦红褐暗部，方便实时微调。")},
        {"breachWallColor", ("破云云壁主橙红色", "破云期云壁内部照明主色（HDR），往红橙调越浓郁越有熔岩感。")},
        {"breachRimColor", ("破云迎光炽金卷边色", "面向洞心的最亮云卷镶边高光色（HDR）。")},
        {"breachDeepOuterColor", ("破云外圈深焦红褐色", "外圈发光衰减与背光暗部云肚的暖褐红底色。")},
        {"breachBodyWarmBlend", ("破云云体暖褐染色强度", "0 保留原暗紫云肚，提高则暗部融向深焦红褐、彻底去沙灰。")},
        {"breachTopRimIntensity", ("破云顶环亮黄高光强度", "专门点亮最上面一圈螺旋云边的高对比度亮黄高光，拉开层次感。")},
        {"breachTopRimColor", ("破云顶环亮黄高光色", "最上圈螺旋边的亮黄强高光色（HDR，高饱和明黄不发白）。")},
        {"lightningEnabled", ("启用云内闪电", "开启后可在「光效」中调节闪电频率、强度和范围。")}
    };
    private static readonly Dictionary<string, string> Labels = new Dictionary<string, string>
    {
        {"cloudShadowEnabled", "启用云影"}, {"cloudShadowSlices", "云影分片数"},
        {"coverage", "云覆盖率"}, {"renderPassEvent", "渲染插入阶段"},
        {"centerXZ", "风暴中心 XZ"}, {"radius", "风暴半径（米）"}, {"blendFactor", "风暴成型度"},
        {"eyeRadiusRatio", "涡眼半径比例"}, {"enableMotionVectors", "风暴运动重投影"}
    };
    private static readonly Dictionary<string, string> Aliases = new Dictionary<string, string>
    {
        {"coverage", "云量 覆盖"}, {"coverageOffset", "风暴覆盖率 云量 覆盖"}, {"breachBlendFactor", "成型度 爆炸后 破云"}, {"density", "厚度 浓度"}, {"primarySteps", "步数 采样次数 raymarch"},
        {"downsampling", "分辨率 降采样 upscale"}, {"reprojectionBlendTime", "TAA 历史 裁剪 拖影 ClipAABB"},
        {"cloudShadowSteps", "步数 采样次数 阴影"}, {"cloudShadowStrength", "阴影 深浅"},
        {"cloudShadowSlices", "分片 分层 slices 阴影"}, {"rotationSpeed", "旋转 漩涡 旋臂 转速"},
        {"inwardFlowSpeed", "向心 内旋"}, {"eyeRadiusRatio", "风暴眼 云眼"},
        {"breachLightIntensity", "破云灯 虚拟灯 金边 内部照明"}, {"breachRimIntensity", "破云灯 金边 卷边 银边"}, {"breachInnerScatter", "破云灯 内散射 通透"},
        {"breachWallColor", "破云灯 颜色 橙红 配色"}, {"breachRimColor", "破云灯 颜色 金边 配色"}, {"breachDeepOuterColor", "破云灯 颜色 红褐 暗褐 配色"},
        {"breachTopRimIntensity", "破云灯 顶环 亮黄 高光 对比度"}, {"breachTopRimColor", "破云灯 顶环 亮黄 高光 颜色"}
    };

    [SerializeField] private ScriptableRendererFeature selectedFeature;
    [SerializeField] private int tab;
    [SerializeField] private int scope = Storm;
    [SerializeField] private string search = "";
    private readonly List<Target> targets = new List<Target>();
    private readonly List<FieldRow>[] rows = {new List<FieldRow>(), new List<FieldRow>(), new List<FieldRow>()};
    private readonly List<int> availableScopes = new List<int>();
    private GUIContent[] targetLabels = Array.Empty<GUIContent>();
    private string[] scopeLabels = Array.Empty<string>();
    private SerializedObject featureObject;
    private Vector2 scroll;
    private readonly float[] stormCenterValues = new float[2];
    private bool refreshTargets;
    private string[] searchTerms = Array.Empty<string>();

    private sealed class Target
    {
        public readonly ScriptableRendererData Renderer;
        public readonly ScriptableRendererFeature Feature;

        public Target(ScriptableRendererData renderer, ScriptableRendererFeature feature)
        {
            Renderer = renderer;
            Feature = feature;
        }
    }

    private sealed class FieldRow
    {
        public string Name, Path, Header, SearchText;
        public GUIContent Label;
        public int Tab;
        public FieldInfo Field;
        public RangeAttribute Range;
        public MinAttribute Min;
        public ColorUsageAttribute Color;
    }

    [MenuItem(MenuPath)]
    private static void Open()
    {
        var window = GetWindow<CloudExerTuningWindow>("体积云调参");
        window.minSize = new Vector2(455, 365);
        window.RefreshTargets(Selection.activeObject);
    }

    private void OnEnable()
    {
        searchTerms = SplitSearch(search);
        refreshTargets = true;
        EditorApplication.projectChanged += OnProjectChanged;
        Undo.undoRedoPerformed += RepaintViews;
    }

    private void OnDisable()
    {
        EditorApplication.projectChanged -= OnProjectChanged;
        Undo.undoRedoPerformed -= RepaintViews;
        featureObject?.Dispose();
        featureObject = null;
    }

    private void OnProjectChanged()
    {
        refreshTargets = true;
        Repaint();
    }

    private void RepaintViews()
    {
        Repaint();
        EditorApplication.QueuePlayerLoopUpdate();
        SceneView.RepaintAll();
    }

    private void RefreshTargets(Object preferred = null)
    {
        refreshTargets = false;
        targets.Clear();
        var visited = new HashSet<ScriptableRendererData>();
        if (GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset pipeline)
        {
            using (var pipelineObject = new SerializedObject(pipeline))
            {
                var list = pipelineObject.FindProperty("m_RendererDataList");
                int defaultIndex = pipelineObject.FindProperty("m_DefaultRendererIndex")?.intValue ?? 0;
                if (list != null && list.isArray)
                {
                    if (defaultIndex >= 0 && defaultIndex < list.arraySize)
                        AddRenderer(list.GetArrayElementAtIndex(defaultIndex).objectReferenceValue as ScriptableRendererData, visited);
                    for (int i = 0; i < list.arraySize; i++)
                        AddRenderer(list.GetArrayElementAtIndex(i).objectReferenceValue as ScriptableRendererData, visited);
                }
            }
        }

        var guids = new HashSet<string>(AssetDatabase.FindAssets("t:ScriptableRendererData"));
        guids.UnionWith(AssetDatabase.FindAssets("t:UniversalRendererData"));
        var paths = new List<string>(guids.Count);
        foreach (string guid in guids) paths.Add(AssetDatabase.GUIDToAssetPath(guid));
        paths.Sort(StringComparer.OrdinalIgnoreCase);
        foreach (string path in paths) AddRenderer(AssetDatabase.LoadAssetAtPath<ScriptableRendererData>(path), visited);

        targetLabels = new GUIContent[targets.Count];
        for (int i = 0; i < targets.Count; i++)
        {
            var target = targets[i];
            string path = AssetDatabase.GetAssetPath(target.Renderer);
            string title = target.Renderer.name;
            if (targets.Exists(other => other != target && other.Renderer.name == target.Renderer.name))
                title = $"{title} · {path} · {target.Feature.name} #{target.Renderer.rendererFeatures.IndexOf(target.Feature) + 1}";
            targetLabels[i] = new GUIContent(title, path);
        }

        var next = preferred == null ? null : targets.Find(item => item.Feature == preferred || item.Renderer == preferred);
        if (next == null) next = targets.Find(item => item.Feature == selectedFeature);
        if (next == null && targets.Count > 0) next = targets[0];
        if (next?.Feature != selectedFeature || featureObject == null) Bind(next?.Feature);
    }

    private void AddRenderer(ScriptableRendererData renderer, HashSet<ScriptableRendererData> visited)
    {
        if (renderer == null || !visited.Add(renderer)) return;
        foreach (var feature in renderer.rendererFeatures)
            if (feature != null && feature.GetType().Name == FeatureName) targets.Add(new Target(renderer, feature));
    }

    private void Bind(ScriptableRendererFeature feature)
    {
        featureObject?.Dispose();
        selectedFeature = feature;
        featureObject = feature == null ? null : new SerializedObject(feature);
        availableScopes.Clear();
        var names = new List<string>();
        for (int i = 0; i < ScopePaths.Length; i++)
        {
            rows[i].Clear();
            if (ScopePaths[i] == null) continue;
            using (var root = featureObject?.FindProperty(ScopePaths[i]))
            {
                if (root == null) continue;
                CollectRows(root, i);
            }
            if (rows[i].Count == 0) continue;
            availableScopes.Add(i);
            names.Add(ScopeNames[i]);
        }
        scopeLabels = names.ToArray();
        if (availableScopes.Count > 0 && !availableScopes.Contains(scope)) scope = availableScopes[0];
        scroll = Vector2.zero;
    }

    private void CollectRows(SerializedProperty root, int group)
    {
        const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
        var settingsType = selectedFeature.GetType().GetField(root.name, flags)?.FieldType;
        string header = "其他参数";
        using (var property = root.Copy())
        using (var end = root.GetEndProperty())
        {
            for (bool valid = property.NextVisible(true); valid && !SerializedProperty.EqualContents(property, end); valid = property.NextVisible(false))
            {
                var field = settingsType?.GetField(property.name, flags);
                header = field?.GetCustomAttribute<HeaderAttribute>()?.header ?? header;
                string original = field?.GetCustomAttribute<InspectorNameAttribute>()?.displayName ?? property.displayName;
                string label = Labels.TryGetValue(property.name, out var friendly) ? friendly : original;
                string detail = field?.GetCustomAttribute<TooltipAttribute>()?.tooltip ?? property.tooltip;
                int fieldTab = GetTab(header, property);
                string heading = ShortHeader(header);
                if (group == Storm)
                {
                    if (StormControls.TryGetValue(property.name, out var control))
                    {
                        label = control.Label;
                        if (!string.IsNullOrEmpty(control.Tip)) detail = control.Tip;
                    }
                    heading = StormHeading(heading, fieldTab);
                }
                string alias = Aliases.TryGetValue(property.name, out var keywords) ? keywords : "";
                rows[group].Add(new FieldRow
                {
                    Name = property.name, Path = property.propertyPath, Header = heading, Field = field,
                    Tab = fieldTab, Label = new GUIContent(label, string.IsNullOrEmpty(detail) ? original : detail),
                    SearchText = $"{label} {original} {property.name} {property.displayName} {header} {detail} {alias} {ScopeNames[group]} {property.propertyPath}",
                    Range = field?.GetCustomAttribute<RangeAttribute>(), Min = field?.GetCustomAttribute<MinAttribute>(),
                    Color = field?.GetCustomAttribute<ColorUsageAttribute>()
                });
            }
        }
    }

    private static string ShortHeader(string header)
    {
        int details = header.IndexOf('（');
        return details < 0 ? header : header.Substring(0, details);
    }


    private static string StormHeading(string heading, int fieldTab)
    {
        if (fieldTab == 5) return heading.StartsWith("6 环", StringComparison.Ordinal) ? "时序稳定" : "采样与分辨率";
        if (heading.StartsWith("总控", StringComparison.Ordinal)) return "位置与规模";
        if (heading.StartsWith("中气旋", StringComparison.Ordinal)) return "涡眼与漏斗";
        if (heading.StartsWith("暗化", StringComparison.Ordinal)) return "云底与涡眼发光";
        if (heading.StartsWith("6 环", StringComparison.Ordinal)) return "环流与对流";
        if (heading == "外圈云裙" && fieldTab == 3) return "周围云联动";
        return heading;
    }

    private static int GetTab(string header, SerializedProperty property)
    {
        string field = property.name;
        if (property.propertyType == SerializedPropertyType.ObjectReference &&
            (field.EndsWith("Shader", StringComparison.Ordinal) || header.Contains("纹理"))) return 6;
        if (header.Contains("云影")) return 4;
        if (field == "downsampling" || field == "primarySteps" || field == "lodDistance" || field == "maxRenderDistance" ||
            field == "minPrimarySteps" || field == "maxDownsampling" || field == "smoothRingBlending" || field == "enableMotionVectors" || header.StartsWith("渲染", StringComparison.Ordinal)) return 5;
        if (header.Contains("光照") || header.Contains("发光") || header.Contains("闪电")) return 2;
        if (header == "风" || header.Contains("差速") || field.StartsWith("surroundingCloud", StringComparison.Ordinal)) return 3;
        if (header.Contains("着色器") || header.Contains("纹理")) return 6;
        return 1;
    }

    private void OnGUI()
    {
        if (refreshTargets) RefreshTargets();
        if (targets.Count == 0 || featureObject == null || selectedFeature == null)
        {
            EditorGUILayout.HelpBox("没有找到包含 CloudExerRendererFeatureV3 的 URP Renderer。", MessageType.Info);
            if (GUILayout.Button("重新搜索 Renderer")) RefreshTargets(Selection.activeObject);
            return;
        }

        DrawToolbar();
        if (scopeLabels.Length == 0)
        {
            EditorGUILayout.HelpBox("当前 Feature 中没有可用的云参数。", MessageType.Info);
            return;
        }

        if (searchTerms.Length == 0)
        {
            int current = scope == Storm ? Mathf.Max(0, Array.IndexOf(StormTabIndices, tab)) : Mathf.Clamp(tab, 0, Tabs.Length - 1);
            int chosen = GUILayout.Toolbar(current, scope == Storm ? StormTabs : Tabs);
            int next = scope == Storm ? StormTabIndices[chosen] : chosen;
            if (next != tab) { tab = next; scroll = Vector2.zero; }
        }
        featureObject.UpdateIfRequiredOrScript();
        using (var view = new EditorGUILayout.ScrollViewScope(scroll))
        {
            scroll = view.scrollPosition;
            float previousWidth = EditorGUIUtility.labelWidth;
            EditorGUIUtility.labelWidth = scope == Storm ? Mathf.Min(205, position.width * 0.40f) : Mathf.Min(265, position.width * 0.48f);
            try { DrawRows(); }
            finally { EditorGUIUtility.labelWidth = previousWidth; }
        }
        if (featureObject.ApplyModifiedProperties()) RepaintViews();
    }

    private void DrawToolbar()
    {
        using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
        {
            int current = targets.FindIndex(item => item.Feature == selectedFeature);
            if (current < 0) { refreshTargets = true; return; }
            GUILayout.Label("Renderer", EditorStyles.miniLabel, GUILayout.Width(53));
            var next = EditorGUILayout.Popup(current, targetLabels, EditorStyles.toolbarPopup);
            if (next != current) Bind(targets[next].Feature);
            if (GUILayout.Button("定位", EditorStyles.toolbarButton, GUILayout.Width(42))) EditorGUIUtility.PingObject(targets[next].Renderer);
            if (GUILayout.Button("刷新", EditorStyles.toolbarButton, GUILayout.Width(42))) refreshTargets = true;
        }
        if (scopeLabels.Length == 0) return;
        using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
        {
            int next = EditorGUILayout.Popup(availableScopes.IndexOf(scope), scopeLabels, EditorStyles.toolbarPopup, GUILayout.Width(80));
            if (availableScopes[next] != scope) { scope = availableScopes[next]; tab = CommonTab; scroll = Vector2.zero; }
            GUILayout.Label("搜索", GUILayout.Width(33));
            GUI.SetNextControlName(SearchName);
            var input = EditorGUILayout.TextField(search, EditorStyles.toolbarSearchField);
            if (GUILayout.Button("清空", EditorStyles.toolbarButton, GUILayout.Width(42))) input = "";
            if (input != search)
            {
                search = input;
                searchTerms = SplitSearch(search);
                scroll = Vector2.zero;
            }
        }
        var evt = Event.current;
        if (evt.type == EventType.KeyDown && (evt.control || evt.command) && evt.keyCode == KeyCode.F)
        {
            EditorGUI.FocusTextInControl(SearchName);
            evt.Use();
        }
    }

    private void DrawRows()
    {
        if (searchTerms.Length > 0)
        {
            bool found = false;
            foreach (int group in availableScopes)
            {
                bool showTitle = true;
                foreach (var row in rows[group])
                {
                    if (!Matches(row.SearchText, searchTerms)) continue;
                    if (showTitle) { DrawHeading(ScopeNames[group]); showTitle = false; }
                    DrawRow(row);
                    found = true;
                }
            }
            if (!found) EditorGUILayout.HelpBox("没有匹配的参数。可以试试「云量」「云影」或「TAA」。", MessageType.Info);
            return;
        }
        if (tab == CommonTab)
        {
            if (scope == Storm)
            {
                foreach (var group in StormQuickGroups)
                {
                    DrawHeading(group.Heading);
                    DrawFields(group.Fields);
                }
            }
            else DrawFields(CommonFields[scope]);
            return;
        }
        string header = null;
        foreach (var row in rows[scope])
        {
            if (row.Tab != tab) continue;
            if (row.Header != header) { header = row.Header; DrawHeading(header); }
            DrawRow(row);
        }
        if (header == null) EditorGUILayout.LabelField("当前分类没有参数。", EditorStyles.miniLabel);
    }


    private void DrawFields(string[] names)
    {
        foreach (string name in names)
        {
            var row = rows[scope].Find(item => item.Name == name);
            if (row != null) DrawRow(row);
        }
    }

    private static string[] SplitSearch(string input) => (input ?? "").Split(new[] {' ', '　', '\t'}, StringSplitOptions.RemoveEmptyEntries);

    private static bool Matches(string text, string[] terms)
    {
        foreach (string term in terms)
            if (text.IndexOf(term, StringComparison.OrdinalIgnoreCase) < 0) return false;
        return true;
    }

    private static void DrawHeading(string title)
    {
        EditorGUILayout.Space(6);
        EditorGUILayout.LabelField(title, EditorStyles.boldLabel);
    }

    private void DrawRow(FieldRow row)
    {
        using (var property = featureObject.FindProperty(row.Path))
        {
            if (property == null) return;
            var label = row.Label;
            // 常见类型直接绘制，避免 Inspector 的 Header 在搜索结果里重复出现。
            EditorGUI.BeginChangeCheck();
            switch (property.propertyType)
            {
                case SerializedPropertyType.Boolean:
                    var toggle = EditorGUILayout.Toggle(label, property.boolValue);
                    if (EditorGUI.EndChangeCheck()) property.boolValue = toggle;
                    break;
                case SerializedPropertyType.Float:
                    var number = row.Range == null ? EditorGUILayout.FloatField(label, property.floatValue) : EditorGUILayout.Slider(label, property.floatValue, row.Range.min, row.Range.max);
                    if (EditorGUI.EndChangeCheck()) property.floatValue = row.Min == null ? number : Mathf.Max(number, row.Min.min);
                    break;
                case SerializedPropertyType.Integer:
                    var integer = row.Range == null ? EditorGUILayout.IntField(label, property.intValue) : EditorGUILayout.IntSlider(label, property.intValue, Mathf.RoundToInt(row.Range.min), Mathf.RoundToInt(row.Range.max));
                    if (EditorGUI.EndChangeCheck()) property.intValue = row.Min == null ? integer : Mathf.Max(integer, Mathf.CeilToInt(row.Min.min));
                    break;
                case SerializedPropertyType.Color:
                    var color = EditorGUILayout.ColorField(label, property.colorValue, true, row.Color?.showAlpha ?? true, row.Color?.hdr ?? false);
                    if (EditorGUI.EndChangeCheck()) property.colorValue = color;
                    break;
                case SerializedPropertyType.Vector2:
                    var vector2 = property.vector2Value;
                    if (row.Path == "superstorm.centerXZ")
                    {
                        stormCenterValues[0] = vector2.x;
                        stormCenterValues[1] = vector2.y;
                        Rect fields = EditorGUI.PrefixLabel(EditorGUILayout.GetControlRect(), label);
                        EditorGUI.MultiFloatField(fields, StormCoordinateLabels, stormCenterValues);
                        vector2 = new Vector2(stormCenterValues[0], stormCenterValues[1]);
                    }
                    else vector2 = EditorGUILayout.Vector2Field(label, vector2);
                    if (EditorGUI.EndChangeCheck()) property.vector2Value = vector2;
                    break;
                case SerializedPropertyType.Vector3:
                    var vector3 = EditorGUILayout.Vector3Field(label, property.vector3Value);
                    if (EditorGUI.EndChangeCheck()) property.vector3Value = vector3;
                    break;
                case SerializedPropertyType.Vector4:
                    var vector4 = EditorGUILayout.Vector4Field(label, property.vector4Value);
                    if (EditorGUI.EndChangeCheck()) property.vector4Value = vector4;
                    break;
                case SerializedPropertyType.ObjectReference:
                    var asset = EditorGUILayout.ObjectField(label, property.objectReferenceValue, row.Field?.FieldType ?? typeof(Object), false);
                    if (EditorGUI.EndChangeCheck()) property.objectReferenceValue = asset;
                    break;
                default:
                    EditorGUILayout.PropertyField(property, label, true);
                    EditorGUI.EndChangeCheck();
                    break;
            }
        }
    }
}
#endif
