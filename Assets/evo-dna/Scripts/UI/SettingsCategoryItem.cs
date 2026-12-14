using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using EvoDNA.Audio;

/// <summary>
/// One settings category button.
/// Root RectTransform is the stable click area; Background is resized per visual state.
/// </summary>
[DisallowMultipleComponent]
public sealed class SettingsCategoryItem : MonoBehaviour,
    IPointerEnterHandler, IPointerExitHandler, IPointerClickHandler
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
    private int lastClickFrame = -1;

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

        // Đảm bảo luôn có ít nhất 1 Graphic nhận Raycast trên vùng bấm của nút danh mục
        Image rootHitImage = GetComponent<Image>();
        if (rootHitImage != null)
        {
            rootHitImage.raycastTarget = true;
            button.targetGraphic = rootHitImage;
            if (background != null && background != rootHitImage)
                background.raycastTarget = false;
        }
        else if (background != null)
        {
            background.raycastTarget = true;
            button.targetGraphic = background;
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
        if (AudioManager.HasInstance) AudioManager.Instance.PlayUiHover();
        RefreshVisual();
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        isHovered = false;
        RefreshVisual();
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        HandleClick();
    }

    private void HandleClick()
    {
        if (lastClickFrame == Time.frameCount) return;
        lastClickFrame = Time.frameCount;

        if (AudioManager.HasInstance) AudioManager.Instance.PlayUiClick();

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
        bool isHoverOnly = !isSelected && isHovered;

        if (background != null)
        {
            background.sprite = state.sprite != null ? state.sprite : normal.sprite;
            background.enabled = background.sprite != null;
            // Tránh nút hover trắng xóa (do sprite hover nền trắng + chữ trắng): phủ màu xanh teal đậm dễ đọc, hòa hợp giữa trạng thái Thường và Đang chọn
            background.color = isHoverOnly
                ? new Color(0.14f, 0.34f, 0.36f, 0.96f)
                : Color.white;
            RectTransform bgRect = background.rectTransform;
            bgRect.anchorMin = new Vector2(0.5f, 0.5f);
            bgRect.anchorMax = new Vector2(0.5f, 0.5f);
            bgRect.pivot = new Vector2(0.5f, 0.5f);
            // Dịch khung mượt sang phải: +8px khi Hover, +20px khi Selected
            Vector2 stateBackgroundOffset = backgroundOffset;
            if (isSelected)
                stateBackgroundOffset.x += 20f;
            else if (isHoverOnly)
                stateBackgroundOffset.x += 8f;
            bgRect.anchoredPosition = stateBackgroundOffset;
            bgRect.sizeDelta = new Vector2(
                Mathf.Max(1f, state.width),
                Mathf.Max(1f, state.height));
            background.type = Image.Type.Simple;
            background.preserveAspect = false;
            Image rootImg = GetComponent<Image>();
            background.raycastTarget = (rootImg == null || background == rootImg);
        }

        if (label != null)
        {
            label.color = isHoverOnly ? Color.white : state.textColor;

            // Khi Selected, chuyển nội dung chữ thành IN HOA.
            // Khi bỏ chọn, khôi phục nguyên văn bản ban đầu.
            if (hasDefaultLabelText)
                label.text = isSelected
                    ? labelDefaultText.ToUpperInvariant()
                    : labelDefaultText;

            // Chữ chuyển sang Bold khi Hover hoặc Selected để rõ nét hơn
            if (hasDefaultFontStyle)
                label.fontStyle = (isSelected || isHoverOnly)
                    ? labelDefaultFontStyle | FontStyles.Bold
                    : labelDefaultFontStyle;

            // Dịch chữ đồng bộ theo khung: +8px khi Hover, +20px khi Selected
            Vector2 stateLabelOffset = labelOffset;
            if (isSelected)
                stateLabelOffset.x += 20f;
            else if (isHoverOnly)
                stateLabelOffset.x += 8f;
            label.rectTransform.anchoredPosition = stateLabelOffset;
            label.raycastTarget = false;
        }
    }
}
