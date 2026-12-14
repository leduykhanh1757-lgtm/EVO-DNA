using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

/// <summary>
/// One settings category button.
/// Root RectTransform is the stable click area; Background is resized per visual state.
/// </summary>
[DisallowMultipleComponent]
public sealed class SettingsCategoryItem : MonoBehaviour,
    IPointerEnterHandler, IPointerExitHandler
{
    [System.Serializable]
    private struct VisualState
    {
        public Sprite sprite;
        [Min(1f)] public float width;
        [Min(1f)] public float height;
        public Color textColor;
    }

    [Header("References")]
    [SerializeField] private Button button;
    [SerializeField] private Image background;
    [SerializeField] private TMP_Text label;

    [Header("Visual states (set each PNG and its displayed size)")]
    [SerializeField] private VisualState normal = new VisualState
    {
        width = 345f, height = 56f, textColor = new Color32(128, 229, 216, 255)
    };
    [SerializeField] private VisualState hover = new VisualState
    {
        width = 345f, height = 56f, textColor = Color.white
    };
    [SerializeField] private VisualState selected = new VisualState
    {
        width = 395f, height = 58f, textColor = Color.black
    };

    [Header("Layout")]
    [Tooltip("Offset the background from the center of the fixed button hit area.")]
    [SerializeField] private Vector2 backgroundOffset;
    [Tooltip("Offset the label from the center of the fixed button hit area.")]
    [SerializeField] private Vector2 labelOffset;

    private SettingsCategoryMenuController menu;
    private FontStyles labelDefaultFontStyle;
    private string labelDefaultText;
    private bool hasDefaultFontStyle;
    private bool hasDefaultLabelText;
    private bool isSelected;
    private bool isHovered;

    private void Awake()
    {
        CacheReferences();
        ConfigureButton();
        menu = GetComponentInParent<SettingsCategoryMenuController>();
        RefreshVisual();
    }

    private void OnEnable()
    {
        CacheReferences();
        ConfigureButton();
        RefreshVisual();
    }

    private void OnDestroy()
    {
        if (button != null)
            button.onClick.RemoveListener(HandleClick);
    }

    private void CacheReferences()
    {
        if (button == null) button = GetComponent<Button>();

        if (background == null)
        {
            Transform t = transform.Find("Background");
            if (t != null) background = t.GetComponent<Image>();
        }

        if (label == null)
        {
            Transform t = transform.Find("Label");
            if (t != null) label = t.GetComponent<TMP_Text>();
        }

        if (label == null)
            label = GetComponentInChildren<TMP_Text>(true);

        if (label != null && !hasDefaultFontStyle)
        {
            labelDefaultFontStyle = label.fontStyle;
            hasDefaultFontStyle = true;
        }

        if (label != null && !hasDefaultLabelText)
        {
            labelDefaultText = label.text;
            hasDefaultLabelText = true;
        }
    }

    private void ConfigureButton()
    {
        if (button == null)
        {
            Debug.LogError($"[SettingsCategoryItem] {name}: thiếu Button.", this);
            return;
        }

        button.transition = Selectable.Transition.None;
        button.interactable = true;
        button.onClick.RemoveListener(HandleClick);
        button.onClick.AddListener(HandleClick);

        if (background != null)
        {
            background.raycastTarget = false;
            button.targetGraphic = null;
        }

        if (label != null)
            label.raycastTarget = false;
    }

    public void Initialize(SettingsCategoryMenuController owner)
    {
        menu = owner;
        CacheReferences();
        ConfigureButton();
        RefreshVisual();
    }

    public void OnPointerEnter(PointerEventData eventData)
    {
        isHovered = true;
        RefreshVisual();
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        isHovered = false;
        RefreshVisual();
    }

    private void HandleClick()
    {
        if (menu == null)
            menu = GetComponentInParent<SettingsCategoryMenuController>();

        if (menu == null)
        {
            Debug.LogError($"[SettingsCategoryItem] {name}: không tìm thấy SettingsCategoryMenuController ở object cha.", this);
            return;
        }

        menu.Select(this);
    }

    public void SetSelected(bool value)
    {
        isSelected = value;
        RefreshVisual();
    }

    private void RefreshVisual()
    {
        VisualState state = isSelected ? selected : (isHovered ? hover : normal);

        if (background != null)
        {
            background.sprite = state.sprite;
            background.enabled = state.sprite != null;
            RectTransform bgRect = background.rectTransform;
            bgRect.anchorMin = new Vector2(0.5f, 0.5f);
            bgRect.anchorMax = new Vector2(0.5f, 0.5f);
            bgRect.pivot = new Vector2(0.5f, 0.5f);
            // Khi Selected, dịch khung sang phải 10px; kích thước giữ nguyên.
            Vector2 stateBackgroundOffset = backgroundOffset;
            if (isSelected)
                stateBackgroundOffset.x += 20f;
            bgRect.anchoredPosition = stateBackgroundOffset;
            bgRect.sizeDelta = new Vector2(
                Mathf.Max(1f, state.width),
                Mathf.Max(1f, state.height));
            background.type = Image.Type.Simple;
            background.preserveAspect = false;
            background.raycastTarget = false;
        }

        if (label != null)
        {
            label.color = state.textColor;

            // Khi Selected, chuyển nội dung chữ thành IN HOA.
            // Khi bỏ chọn, khôi phục nguyên văn bản ban đầu.
            if (hasDefaultLabelText)
                label.text = isSelected
                    ? labelDefaultText.ToUpperInvariant()
                    : labelDefaultText;

            // Chỉ chữ ở trạng thái Selected chuyển sang Bold.
            if (hasDefaultFontStyle)
                label.fontStyle = isSelected
                    ? labelDefaultFontStyle | FontStyles.Bold
                    : labelDefaultFontStyle;

            // Khi Selected, dịch chữ sang phải 10px.
            Vector2 stateLabelOffset = labelOffset;
            if (isSelected)
                stateLabelOffset.x += 20f;
            label.rectTransform.anchoredPosition = stateLabelOffset;
            label.raycastTarget = false;
        }
    }
}
