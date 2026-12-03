using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

// Builds UI pieces in code, all in the same style (warm golden hour colours).
// That way the menus don't have to be placed by hand in the scene.
public static class UIFactory
{
    // --------------------
    // Style
    // --------------------

    public static readonly Color PanelColor = new Color(0.07f, 0.055f, 0.045f, 0.92f);
    public static readonly Color PanelLight = new Color(0.14f, 0.11f, 0.085f, 0.95f);
    public static readonly Color Accent = new Color(1f, 0.72f, 0.32f);
    public static readonly Color AccentDark = new Color(0.82f, 0.55f, 0.2f);
    public static readonly Color TextColor = new Color(0.96f, 0.93f, 0.88f);
    public static readonly Color TextDim = new Color(0.96f, 0.93f, 0.88f, 0.55f);
    public static readonly Color ErrorColor = new Color(1f, 0.45f, 0.35f);

    private static readonly Color ButtonNormal = new Color(0.17f, 0.13f, 0.1f, 0.95f);
    private static readonly Color ButtonHover = new Color(0.3f, 0.21f, 0.13f, 1f);
    private static readonly Color ButtonPressed = new Color(0.42f, 0.29f, 0.15f, 1f);

    // --------------------
    // Basics
    // --------------------

    public static Canvas CreateCanvas(string name, int sortingOrder, Transform parent)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);

        Canvas canvas = go.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = sortingOrder;

        CanvasScaler scaler = go.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        go.AddComponent<GraphicRaycaster>();
        return canvas;
    }

    public static RectTransform Rect(string name, Transform parent)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        go.transform.SetParent(parent, false);
        return (RectTransform)go.transform;
    }

    // Fills the parent, with optional margins.
    public static void Stretch(RectTransform rt, float left = 0f, float top = 0f, float right = 0f, float bottom = 0f)
    {
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = new Vector2(left, bottom);
        rt.offsetMax = new Vector2(-right, -top);
    }

    public static Image Image(Transform parent, string name, Color color)
    {
        RectTransform rt = Rect(name, parent);
        Image image = rt.gameObject.AddComponent<Image>();
        image.color = color;
        return image;
    }

    public static TMP_Text Text(
        Transform parent,
        string text,
        float size,
        Color color,
        TextAlignmentOptions alignment = TextAlignmentOptions.Left,
        FontStyles style = FontStyles.Normal)
    {
        RectTransform rt = Rect("Text", parent);
        TextMeshProUGUI tmp = rt.gameObject.AddComponent<TextMeshProUGUI>();
        tmp.text = text;
        tmp.fontSize = size;
        tmp.color = color;
        tmp.alignment = alignment;
        tmp.fontStyle = style;
        tmp.raycastTarget = false;
        tmp.textWrappingMode = TextWrappingModes.Normal;
        return tmp;
    }

    public static VerticalLayoutGroup Vertical(GameObject go, float spacing, RectOffset padding = null)
    {
        VerticalLayoutGroup layout = go.AddComponent<VerticalLayoutGroup>();
        layout.spacing = spacing;
        layout.padding = padding ?? new RectOffset(0, 0, 0, 0);
        layout.childControlWidth = true;
        layout.childControlHeight = true;
        layout.childForceExpandWidth = true;
        layout.childForceExpandHeight = false;
        return layout;
    }

    public static HorizontalLayoutGroup Horizontal(GameObject go, float spacing)
    {
        HorizontalLayoutGroup layout = go.AddComponent<HorizontalLayoutGroup>();
        layout.spacing = spacing;
        layout.childControlWidth = true;
        layout.childControlHeight = true;
        layout.childForceExpandWidth = false;
        layout.childForceExpandHeight = true;
        layout.childAlignment = TextAnchor.MiddleLeft;
        return layout;
    }

    public static LayoutElement Size(GameObject go, float height = -1f, float width = -1f, float flexibleWidth = -1f)
    {
        LayoutElement element = go.GetComponent<LayoutElement>();

        if (element == null)
            element = go.AddComponent<LayoutElement>();

        if (height >= 0f)
        {
            element.minHeight = height;
            element.preferredHeight = height;
        }

        if (width >= 0f)
        {
            element.minWidth = width;
            element.preferredWidth = width;
        }

        if (flexibleWidth >= 0f)
            element.flexibleWidth = flexibleWidth;

        return element;
    }

    // Empty space in a layout.
    public static void Spacer(Transform parent, float height)
    {
        Size(Rect("Spacer", parent).gameObject, height);
    }

    // --------------------
    // Controls
    // --------------------

    public static Button Button(Transform parent, string label, UnityAction onClick, bool primary = false, float height = 60f, float fontSize = 24f)
    {
        Image background = Image(parent, "Button " + label, Color.white);
        Button button = background.gameObject.AddComponent<Button>();
        button.targetGraphic = background;

        ColorBlock colors = button.colors;
        colors.normalColor = primary ? Accent : ButtonNormal;
        colors.highlightedColor = primary ? new Color(1f, 0.82f, 0.5f) : ButtonHover;
        colors.pressedColor = primary ? AccentDark : ButtonPressed;
        colors.selectedColor = colors.normalColor;
        colors.disabledColor = new Color(0.2f, 0.18f, 0.16f, 0.6f);
        colors.colorMultiplier = 1f;
        colors.fadeDuration = 0.08f;
        button.colors = colors;

        // No lingering "selected" colour after a click.
        button.navigation = new Navigation { mode = Navigation.Mode.None };

        TMP_Text text = Text(background.transform, label, fontSize,
            primary ? new Color(0.12f, 0.08f, 0.04f) : TextColor,
            TextAlignmentOptions.Center, FontStyles.Bold);
        Stretch(text.rectTransform, 16f, 0f, 16f, 0f);

        if (onClick != null)
            button.onClick.AddListener(onClick);

        Size(background.gameObject, height);
        return button;
    }

    public static void SetButtonLabel(Button button, string label)
    {
        TMP_Text text = button.GetComponentInChildren<TMP_Text>();

        if (text != null)
            text.text = label;
    }

    public static Slider Slider(Transform parent, float min, float max, float value, bool wholeNumbers, UnityAction<float> onChange)
    {
        RectTransform root = Rect("Slider", parent);
        Size(root.gameObject, 28f, -1f, 1f);

        Image background = Image(root, "Background", PanelLight);
        Stretch(background.rectTransform, 0f, 10f, 0f, 10f);

        RectTransform fillArea = Rect("Fill Area", root);
        Stretch(fillArea, 0f, 10f, 0f, 10f);

        Image fill = Image(fillArea, "Fill", Accent);
        fill.rectTransform.sizeDelta = Vector2.zero;

        RectTransform handleArea = Rect("Handle Area", root);
        Stretch(handleArea, 9f, 0f, 9f, 0f);

        Image handle = Image(handleArea, "Handle", TextColor);
        handle.rectTransform.sizeDelta = new Vector2(18f, 0f);

        Slider slider = root.gameObject.AddComponent<Slider>();
        slider.fillRect = fill.rectTransform;
        slider.handleRect = handle.rectTransform;
        slider.targetGraphic = handle;
        slider.direction = UnityEngine.UI.Slider.Direction.LeftToRight;
        slider.minValue = min;
        slider.maxValue = max;
        slider.wholeNumbers = wholeNumbers;
        slider.navigation = new Navigation { mode = Navigation.Mode.None };
        slider.SetValueWithoutNotify(value);

        if (onChange != null)
            slider.onValueChanged.AddListener(onChange);

        return slider;
    }

    public static Toggle Toggle(Transform parent, bool value, UnityAction<bool> onChange)
    {
        Image background = Image(parent, "Toggle", PanelLight);
        Size(background.gameObject, 32f, 32f);

        Image check = Image(background.transform, "Checkmark", Accent);
        Stretch(check.rectTransform, 7f, 7f, 7f, 7f);

        Toggle toggle = background.gameObject.AddComponent<Toggle>();
        toggle.targetGraphic = background;
        toggle.graphic = check;
        toggle.navigation = new Navigation { mode = Navigation.Mode.None };
        toggle.SetIsOnWithoutNotify(value);

        if (onChange != null)
            toggle.onValueChanged.AddListener(onChange);

        return toggle;
    }

    public static TMP_InputField InputField(Transform parent, string value, string placeholder, int characterLimit, UnityAction<string> onChange)
    {
        Image background = Image(parent, "InputField", PanelLight);
        Size(background.gameObject, 52f);

        // Off until everything is hooked up, otherwise the input field complains in OnEnable.
        background.gameObject.SetActive(false);

        RectTransform textArea = Rect("Text Area", background.transform);
        Stretch(textArea, 16f, 6f, 16f, 6f);
        textArea.gameObject.AddComponent<RectMask2D>();

        TMP_Text placeholderText = Text(textArea, placeholder, 22f, TextDim, TextAlignmentOptions.Left, FontStyles.Italic);
        Stretch(placeholderText.rectTransform);
        placeholderText.textWrappingMode = TextWrappingModes.NoWrap;

        TMP_Text text = Text(textArea, "", 22f, TextColor, TextAlignmentOptions.Left);
        Stretch(text.rectTransform);
        text.textWrappingMode = TextWrappingModes.NoWrap;

        TMP_InputField input = background.gameObject.AddComponent<TMP_InputField>();
        input.targetGraphic = background;
        input.textViewport = textArea;
        input.textComponent = text;
        input.placeholder = placeholderText;
        input.characterLimit = characterLimit;
        input.caretColor = Accent;
        input.customCaretColor = true;
        input.selectionColor = new Color(1f, 0.72f, 0.32f, 0.35f);
        input.navigation = new Navigation { mode = Navigation.Mode.None };

        background.gameObject.SetActive(true);
        input.SetTextWithoutNotify(value ?? "");

        if (onChange != null)
            input.onValueChanged.AddListener(onChange);

        return input;
    }

    // Small buttons left and right of a value: "<  Fair (100 ms)  >".
    public static TMP_Text Cycler(Transform parent, string value, UnityAction onPrevious, UnityAction onNext)
    {
        RectTransform row = Rect("Cycler", parent);
        Horizontal(row.gameObject, 8f);
        Size(row.gameObject, 44f);

        Button previous = Button(row, "<", onPrevious, false, 44f, 22f);
        Size(previous.gameObject, 44f, 48f);

        Image valueBackground = Image(row, "Value", PanelLight);
        Size(valueBackground.gameObject, 44f, -1f, 1f);

        TMP_Text label = Text(valueBackground.transform, value, 20f, TextColor, TextAlignmentOptions.Center);
        Stretch(label.rectTransform, 8f, 0f, 8f, 0f);

        Button next = Button(row, ">", onNext, false, 44f, 22f);
        Size(next.gameObject, 44f, 48f);

        return label;
    }

    // Label left, control right.
    public static Transform Row(Transform parent, string label, float labelWidth = 260f, float height = 44f)
    {
        RectTransform row = Rect("Row " + label, parent);
        Horizontal(row.gameObject, 16f);
        Size(row.gameObject, height);

        TMP_Text text = Text(row, label, 22f, TextColor, TextAlignmentOptions.Left);
        Size(text.gameObject, -1f, labelWidth);

        return row;
    }

    // Header above a page.
    public static TMP_Text Header(Transform parent, string text)
    {
        TMP_Text header = Text(parent, text, 30f, Accent, TextAlignmentOptions.Left, FontStyles.Bold);
        Size(header.gameObject, 44f);
        return header;
    }
}
