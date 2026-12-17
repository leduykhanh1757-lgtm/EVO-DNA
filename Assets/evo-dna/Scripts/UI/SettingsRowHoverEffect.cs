using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// Hover effect for a Settings row:
/// - Shows a PNG frame behind the row contents.
/// - Makes only the assigned row label bold.
/// - Restores the original label style when the pointer exits.
/// Attach this component to each row root (WindowMode_Row, Resolution_Row,
/// VSync_Row, Brightness_Row, etc.).
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(RectTransform))]
[RequireComponent(typeof(Image))]
public sealed class SettingsRowHoverEffect : MonoBehaviour,
    IPointerEnterHandler, IPointerExitHandler,
    ISelectHandler, IDeselectHandler
{
    [Header("Row Label")]
    [SerializeField] private TMP_Text tmpLabel;
    [SerializeField] private Text legacyLabel;

    [Header("Hover Frame")]
    [Tooltip("PNG sprite used as the frame surrounding the whole row.")]
    [SerializeField] private Sprite hoverFrameSprite;

    [Tooltip("Inset of the frame from the row edges (Left, Bottom, Right, Top).")]
    [SerializeField] private Vector4 frameInsets = Vector4.zero;

    [Tooltip("Optional tint for the PNG frame. Keep white to preserve the PNG's original colors.")]
    [SerializeField] private Color frameTint = Color.white;

    private Image hitArea;
    private Image hoverFrame;
    private bool pointerInside;
    private bool selected;

    [Header("Hover Label Color")]
    [Tooltip("Label color while the pointer is over this row.")]
    [SerializeField] private Color hoverLabelColor = Color.white;

    private FontStyles originalTmpStyle;
    private FontStyle originalLegacyStyle;
    private Color originalTmpColor = Color.white;
    private Color originalLegacyColor = Color.white;
    private bool cachedTmpStyle;
    private bool cachedLegacyStyle;
    private bool cachedTmpColor;
    private bool cachedLegacyColor;

    private bool hoverFrameInitialized;

    private void Awake()
    {
        hitArea = GetComponent<Image>();

        // Transparent row image receives pointer events in the empty parts
        // of the row. Child controls remain above it and keep their own raycasts.
        Color hitColor = hitArea.color;
        hitColor.a = 0f;
        hitArea.color = hitColor;
        hitArea.raycastTarget = true;

        CacheLabelStyle();
    }

    private void Start()
    {
        // Tạo HoverFrame trong Start() thay vì Awake()/OnValidate() để tránh cảnh báo SendMessage của Unity UI
        CreateOrUpdateHoverFrame();
        hoverFrameInitialized = true;
        RefreshVisual();
    }

    private void OnEnable()
    {
        pointerInside = false;
        selected = false;
        if (hoverFrameInitialized)
            RefreshVisual();
    }

    private void OnDisable()
    {
        pointerInside = false;
        selected = false;
        if (hoverFrameInitialized)
            RefreshVisual();
    }

    private void OnValidate()
    {
        // Không tạo/SetParent GameObject trong OnValidate để tránh spam cảnh báo SendMessage
    }

    public void OnPointerEnter(PointerEventData eventData)
    {
        pointerInside = true;
        RefreshVisual();
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        pointerInside = false;
        RefreshVisual();
    }

    public void OnSelect(BaseEventData eventData)
    {
        selected = true;
        RefreshVisual();
    }

    public void OnDeselect(BaseEventData eventData)
    {
        selected = false;
        RefreshVisual();
    }

    private void CacheLabelStyle()
    {
        if (tmpLabel != null)
        {
            originalTmpStyle = tmpLabel.fontStyle;
            originalTmpColor = tmpLabel.color;
            cachedTmpStyle = true;
            cachedTmpColor = true;
        }

        if (legacyLabel != null)
        {
            originalLegacyStyle = legacyLabel.fontStyle;
            originalLegacyColor = legacyLabel.color;
            cachedLegacyStyle = true;
            cachedLegacyColor = true;
        }
    }

    private void CreateOrUpdateHoverFrame()
    {
        if (hoverFrame == null)
        {
            Transform existing = transform.Find("HoverFrame");
            if (existing != null)
                hoverFrame = existing.GetComponent<Image>();
        }

        if (hoverFrame == null)
        {
            GameObject frameObject = new GameObject(
                "HoverFrame", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            frameObject.transform.SetParent(transform, false);
            hoverFrame = frameObject.GetComponent<Image>();
        }

        RectTransform frameRect = hoverFrame.rectTransform;
        frameRect.anchorMin = Vector2.zero;
        frameRect.anchorMax = Vector2.one;
        frameRect.pivot = new Vector2(0.5f, 0.5f);
        frameRect.offsetMin = new Vector2(frameInsets.x, frameInsets.y);
        frameRect.offsetMax = new Vector2(-frameInsets.z, -frameInsets.w);
        frameRect.localScale = Vector3.one;

        hoverFrame.sprite = hoverFrameSprite;
        hoverFrame.type = Image.Type.Simple;
        hoverFrame.preserveAspect = false;
        hoverFrame.color = frameTint;
        hoverFrame.raycastTarget = false;

        // Keep the frame as the FIRST child so it renders behind all row
        // labels, buttons, sliders, and value texts.
        hoverFrame.transform.SetAsFirstSibling();
        hoverFrame.gameObject.SetActive(false);
    }

    private void RefreshVisual()
    {
        bool active = pointerInside || selected;

        if (hoverFrame != null)
        {
            bool showFrame = active && hoverFrameSprite != null;

            if (showFrame)
            {
                // Re-assert the bottom sibling order whenever hover becomes active,
                // so the frame stays behind the row's interactive/content elements.
                hoverFrame.transform.SetAsFirstSibling();
                hoverFrame.sprite = hoverFrameSprite;
                hoverFrame.color = frameTint;
                hoverFrame.raycastTarget = false;
            }

            hoverFrame.gameObject.SetActive(showFrame);
        }

        if (tmpLabel != null)
        {
            tmpLabel.fontStyle = active
                ? originalTmpStyle | FontStyles.Bold
                : (cachedTmpStyle ? originalTmpStyle : FontStyles.Normal);

            tmpLabel.color = active
                ? hoverLabelColor
                : (cachedTmpColor ? originalTmpColor : Color.white);
        }

        if (legacyLabel != null)
        {
            legacyLabel.fontStyle = active
                ? FontStyle.Bold
                : (cachedLegacyStyle ? originalLegacyStyle : FontStyle.Normal);

            legacyLabel.color = active
                ? hoverLabelColor
                : (cachedLegacyColor ? originalLegacyColor : Color.white);
        }
    }
}
