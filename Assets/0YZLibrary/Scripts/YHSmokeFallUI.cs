using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
#if UNITY_EDITOR
using UnityEditor;
#endif

[DisallowMultipleComponent]
public sealed class YHSmokeFallUI : MonoBehaviour
{
    private const string SceneName = "Overview Scene Normal";
    private const string VisiblePrefKey = "YHSmokeFallUI.ShowUI";
    private const string ToggleMenuPath = "Tools/显示烟雾下落 UI";
    private const float DefaultSpeed = 10f;
    private static readonly Color32 PanelColor = new Color32(17, 24, 36, 246);
    private static readonly Color32 TextColor = new Color32(240, 245, 252, 255);
    private static readonly Color32 MutedColor = new Color32(160, 178, 201, 255);
    private static readonly Color32 AccentColor = new Color32(255, 148, 105, 255);

    [Header("面板显示控制")]
    [InspectorName("显示烟雾下落 UI")]
    public bool showUI = true;
    [InspectorName("显隐快捷键 (None 关闭)")]
    public KeyCode toggleKey = KeyCode.H;

    private static YHSmokeFallUI activeInstance;
    private static bool? pendingGlobalVisibility;

    private ParticleSystem smoke;
    private Canvas cachedCanvas;
    private GameObject panelRoot;
    private float resetHeight;
    private Text speedText, buttonText;
    private Font font, ownedFont;
    private Sprite rounded;
    private Texture2D roundedTexture;
    private float speed = DefaultSpeed;
    private bool falling, chinese;
    private bool lastAppliedVisible = true;

    public static void SetGlobalVisible(bool visible)
    {
        pendingGlobalVisibility = visible;
        if (activeInstance != null)
        {
            activeInstance.SetVisible(visible);
        }
    }

    public void SetVisible(bool visible)
    {
        showUI = visible;
        ApplyVisibility(force: true);
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Register()
    {
        pendingGlobalVisibility = null;
        activeInstance = null;
        SceneManager.sceneLoaded -= AddPanel;
        SceneManager.sceneLoaded += AddPanel;
    }

    private static void AddPanel(Scene scene, LoadSceneMode mode)
    {
        if (scene.name != SceneName) return;

        foreach (var root in scene.GetRootGameObjects())
        {
            if (root.name != "YHSmoke" || !root.activeInHierarchy || !root.TryGetComponent<ParticleSystem>(out var smoke)) continue;
            var hud = new GameObject("YHSmoke Fall UI", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            SceneManager.MoveGameObjectToScene(hud, scene);
            var controller = hud.AddComponent<YHSmokeFallUI>();
            controller.smoke = smoke;
            controller.resetHeight = root.transform.position.y;
            controller.BuildPanel();
            return;
        }
    }

    private void BuildPanel()
    {
        activeInstance = this;
        cachedCanvas = GetComponent<Canvas>();
        cachedCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
        cachedCanvas.sortingOrder = 50;
        var scaler = GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.matchWidthOrHeight = 0.5f;

        ownedFont = Font.CreateDynamicFontFromOSFont(new[] { "Microsoft YaHei UI", "Microsoft YaHei", "SimHei" }, 20);
        chinese = ownedFont != null && ownedFont.HasCharacter('落');
        font = chinese ? ownedFont : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        rounded = CreateRoundedSprite();

        RectTransform panel = Place("Fall Controls", transform, new Rect(24, 24, 252, 132));
        panelRoot = panel.gameObject;
        Paint(panel, PanelColor);
        Label("Title", panel, new Rect(14, 8, 154, 26), chinese ? "烟雾下落" : "Smoke descent", 20, FontStyle.Bold,
            TextAnchor.MiddleLeft, TextColor);
        string hideLabel = toggleKey != KeyCode.None
            ? (chinese ? $"隐藏 ({toggleKey})" : $"Hide ({toggleKey})")
            : (chinese ? "隐藏" : "Hide");
        BuildButton(panel, "Hide Button", new Rect(174, 9, 64, 24), hideLabel,
            new Color32(42, 54, 72, 255), MutedColor, HidePanel, 12);
        Label("Speed Label", panel, new Rect(14, 36, 120, 20), chinese ? "下落速度" : "Fall speed", 14, FontStyle.Normal,
            TextAnchor.MiddleLeft, MutedColor);
        speedText = Label("Speed Value", panel, new Rect(146, 36, 92, 20), "", 14, FontStyle.Bold,
            TextAnchor.MiddleRight, AccentColor);
        BuildSlider(panel);

        buttonText = BuildButton(panel, "Fall Button", new Rect(14, 84, 108, 34), "", AccentColor, PanelColor, ToggleFalling);
        string resetLabel = chinese ? $"回到 Y {resetHeight:0.#}" : $"Reset Y {resetHeight:0.#}";
        var secondary = new Color32(50, 64, 83, 255);
        BuildButton(panel, "Reset Height", new Rect(130, 84, 108, 34), resetLabel, secondary, TextColor, ResetHeight);
        RefreshButtonText();

        showUI = pendingGlobalVisibility.HasValue
            ? pendingGlobalVisibility.Value
            : PlayerPrefs.GetInt(VisiblePrefKey, 1) != 0;
        ApplyVisibility(force: true);
    }

    private Text BuildButton(RectTransform parent, string objectName, Rect bounds, string caption, Color color,
        Color textColor, UnityEngine.Events.UnityAction onClick, int fontSize = 15)
    {
        RectTransform rect = Place(objectName, parent, bounds);
        Image image = Paint(rect, Color.white);
        image.raycastTarget = true;
        var button = rect.gameObject.AddComponent<Button>();
        button.targetGraphic = image;
        SetSelectableColors(button, color, Color.Lerp(color, Color.white, 0.18f), Color.Lerp(color, Color.black, 0.15f));
        button.onClick.AddListener(onClick);
        return Label("Button Text", rect, new Rect(0, 0, bounds.width, bounds.height), caption, fontSize, FontStyle.Bold,
            TextAnchor.MiddleCenter, textColor);
    }

    private void BuildSlider(RectTransform panel)
    {
        RectTransform sliderRect = Place("Speed Slider", panel, new Rect(14, 55, 224, 27));
        var slider = sliderRect.gameObject.AddComponent<Slider>();
        var hitArea = sliderRect.gameObject.AddComponent<Image>();
        hitArea.color = Color.clear;
        Paint(Place("Track", sliderRect, new Rect(0, 10, 224, 7)), new Color32(62, 76, 96, 255));

        RectTransform fillArea = Place("Fill Area", sliderRect, new Rect(0, 10, 224, 7));
        RectTransform fill = Place("Fill", fillArea, new Rect(0, 0, 224, 7));
        fill.anchorMin = Vector2.zero;
        fill.anchorMax = Vector2.one;
        fill.offsetMin = fill.offsetMax = Vector2.zero;
        Paint(fill, AccentColor);

        RectTransform handleArea = Place("Handle Area", sliderRect, new Rect(9, 13.5f, 206, 0));
        RectTransform handle = Place("Handle", handleArea, new Rect(0, -9, 18, 18));
        handle.pivot = new Vector2(0.5f, 0.5f);
        handle.anchoredPosition = Vector2.zero;
        var handleImage = Paint(handle, Color.white);
        handleImage.raycastTarget = true;

        slider.fillRect = fill;
        slider.handleRect = handle;
        slider.targetGraphic = handleImage;
        SetSelectableColors(slider, TextColor, Color.white, AccentColor);
        slider.minValue = 1f;
        slider.maxValue = 50f;
        slider.wholeNumbers = true;
        slider.SetValueWithoutNotify(DefaultSpeed);
        slider.onValueChanged.AddListener(SetSpeed);
        SetSpeed(DefaultSpeed);
    }

    private void OnValidate()
    {
        ApplyVisibility(force: true);
    }

    private void Update()
    {
        if (toggleKey != KeyCode.None && Input.GetKeyDown(toggleKey))
        {
            SetVisibleAndSave(!showUI);
        }
        ApplyVisibility(force: false);

        if (falling && smoke != null)
            smoke.transform.position += Vector3.down * (speed * Time.deltaTime);
    }

    private void HidePanel()
    {
        SetVisibleAndSave(false);
    }

    private void SetVisibleAndSave(bool visible)
    {
        showUI = visible;
        PlayerPrefs.SetInt(VisiblePrefKey, visible ? 1 : 0);
        PlayerPrefs.Save();
        ApplyVisibility(force: true);
    }

    private void ApplyVisibility(bool force)
    {
        if (!force && showUI == lastAppliedVisible) return;
        lastAppliedVisible = showUI;
        if (panelRoot != null && panelRoot.activeSelf != showUI)
            panelRoot.SetActive(showUI);
        if (cachedCanvas != null && cachedCanvas.enabled != showUI)
            cachedCanvas.enabled = showUI;
    }

#if UNITY_EDITOR
    [MenuItem(ToggleMenuPath)]
    private static void ToggleMenuVisibility()
    {
        bool current = activeInstance != null
            ? activeInstance.showUI
            : PlayerPrefs.GetInt(VisiblePrefKey, 1) != 0;
        bool next = !current;
        PlayerPrefs.SetInt(VisiblePrefKey, next ? 1 : 0);
        PlayerPrefs.Save();
        if (activeInstance != null)
            activeInstance.SetVisible(next);
        Menu.SetChecked(ToggleMenuPath, next);
    }

    [MenuItem(ToggleMenuPath, true)]
    private static bool ValidateToggleMenuVisibility()
    {
        bool current = activeInstance != null
            ? activeInstance.showUI
            : PlayerPrefs.GetInt(VisiblePrefKey, 1) != 0;
        Menu.SetChecked(ToggleMenuPath, current);
        return true;
    }
#endif

    private void ToggleFalling()
    {
        falling = !falling;
        RefreshButtonText();
    }

    private void ResetHeight()
    {
        if (smoke == null) return;
        falling = false;
        RefreshButtonText();
        smoke.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        Vector3 position = smoke.transform.position;
        position.y = resetHeight;
        smoke.transform.position = position;
        smoke.Play(true);
    }

    private void RefreshButtonText()
    {
        if (chinese) buttonText.text = falling ? "暂停下落" : "开始下落";
        else buttonText.text = falling ? "Pause descent" : "Start descent";
    }

    private void SetSpeed(float value)
    {
        speed = value;
        speedText.text = $"{value:0} m/s";
    }

    private static RectTransform Place(string objectName, Transform parent, Rect bounds)
    {
        var rect = new GameObject(objectName, typeof(RectTransform)).GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0f, 1f);
        rect.anchoredPosition = new Vector2(bounds.x, -bounds.y);
        rect.sizeDelta = bounds.size;
        return rect;
    }

    private Text Label(string objectName, Transform parent, Rect bounds, string caption, int size, FontStyle style, TextAnchor align, Color color)
    {
        var label = Place(objectName, parent, bounds).gameObject.AddComponent<Text>();
        label.font = font;
        label.fontSize = size;
        label.fontStyle = style;
        label.alignment = align;
        label.text = caption;
        label.color = color;
        label.raycastTarget = false;
        return label;
    }

    private Image Paint(RectTransform rect, Color color)
    {
        var image = rect.gameObject.AddComponent<Image>();
        image.sprite = rounded;
        image.type = Image.Type.Sliced;
        image.color = color;
        image.raycastTarget = false;
        return image;
    }

    private static void SetSelectableColors(Selectable selectable, Color normal, Color hover, Color pressed)
    {
        ColorBlock colors = selectable.colors;
        colors.normalColor = normal;
        colors.highlightedColor = colors.selectedColor = hover;
        colors.pressedColor = pressed;
        selectable.colors = colors;
    }

    private Sprite CreateRoundedSprite()
    {
        const int size = 32;
        const float radius = 12f;
        roundedTexture = new Texture2D(size, size, TextureFormat.RGBA32, false);
        roundedTexture.wrapMode = TextureWrapMode.Clamp;
        var pixels = new Color32[size * size];
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            float dx = Mathf.Max(radius - Mathf.Min(x + 0.5f, size - x - 0.5f), 0f);
            float dy = Mathf.Max(radius - Mathf.Min(y + 0.5f, size - y - 0.5f), 0f);
            float opacity = Mathf.Clamp01(radius + 0.5f - Mathf.Sqrt(dx * dx + dy * dy));
            pixels[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(opacity * 255f));
        }
        roundedTexture.SetPixels32(pixels);
        roundedTexture.Apply(false, true);
        return Sprite.Create(roundedTexture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f, 0,
            SpriteMeshType.FullRect, new Vector4(radius, radius, radius, radius));
    }

    private void OnDestroy()
    {
        if (activeInstance == this) activeInstance = null;
        Destroy(rounded);
        Destroy(roundedTexture);
        if (ownedFont != null) Destroy(ownedFont);
    }
}

