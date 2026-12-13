using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public class PopupUI : MonoBehaviour
{
    [Header("Popup Content")]
    [SerializeField] private TMP_Text titleText;
    [SerializeField] private TMP_Text messageText;

    [Header("Buttons - Normal")]
    [SerializeField] private Button cancelButton;
    [SerializeField] private Button confirmButton;

    [Header("Buttons - Hover Images")]
    [SerializeField] private Image cancelHoverImage;
    [SerializeField] private Image confirmHoverImage;

    [Header("Hover Text")]
    [SerializeField] private Color hoverTextColor = new Color32(0, 8, 8, 255);

    private Action onCancel;
    private Action onConfirm;

    private Image cancelNormalImage;
    private Image confirmNormalImage;

    private TMP_Text cancelText;
    private TMP_Text confirmText;

    private Color cancelNormalImageColor = Color.white;
    private Color confirmNormalImageColor = Color.white;
    private Color cancelNormalTextColor = Color.white;
    private Color confirmNormalTextColor = Color.white;

    // Lưu vị trí ban đầu để khôi phục khi popup xác nhận dùng lại hai nút.
    private RectTransform cancelButtonRect;
    private Vector2 cancelButtonOriginalAnchoredPosition;
    private bool hasCachedCancelButtonPosition;

    private void Awake()
    {
        CacheReferences();

        if (cancelButton != null)
        {
            cancelButtonRect = cancelButton.GetComponent<RectTransform>();
            if (cancelButtonRect != null)
            {
                cancelButtonOriginalAnchoredPosition = cancelButtonRect.anchoredPosition;
                hasCachedCancelButtonPosition = true;
            }
        }

        ConfigureHoverImage(cancelHoverImage);
        ConfigureHoverImage(confirmHoverImage);

        ConfigureButtonHover(cancelButton, true);
        ConfigureButtonHover(confirmButton, false);

        SetHover(false, true);
        SetHover(false, false);
    }

    private void CacheReferences()
    {
        if (cancelButton != null)
        {
            cancelNormalImage = cancelButton.targetGraphic as Image;
            if (cancelNormalImage == null)
                cancelNormalImage = cancelButton.GetComponent<Image>();

            cancelText = cancelButton.GetComponentInChildren<TMP_Text>(true);

            if (cancelNormalImage != null)
                cancelNormalImageColor = cancelNormalImage.color;

            if (cancelText != null)
                cancelNormalTextColor = cancelText.color;
        }

        if (confirmButton != null)
        {
            confirmNormalImage = confirmButton.targetGraphic as Image;
            if (confirmNormalImage == null)
                confirmNormalImage = confirmButton.GetComponent<Image>();

            confirmText = confirmButton.GetComponentInChildren<TMP_Text>(true);

            if (confirmNormalImage != null)
                confirmNormalImageColor = confirmNormalImage.color;

            if (confirmText != null)
                confirmNormalTextColor = confirmText.color;
        }
    }

    private void ConfigureHoverImage(Image hoverImage)
    {
        if (hoverImage == null)
            return;

        // Hover image is visual only; the Button's normal Image remains
        // responsible for receiving pointer raycasts.
        hoverImage.raycastTarget = false;
        hoverImage.preserveAspect = false;
        hoverImage.gameObject.SetActive(false);
    }

    private void ConfigureButtonHover(Button button, bool isCancel)
    {
        if (button == null)
        {
            Debug.LogError("[PopupUI] Chưa gán Button trong Inspector.", this);
            return;
        }

        button.transition = Selectable.Transition.None;

        Image normalImage = isCancel ? cancelNormalImage : confirmNormalImage;
        if (normalImage != null)
        {
            normalImage.raycastTarget = true;
            button.targetGraphic = normalImage;
        }

        EventTrigger trigger = button.GetComponent<EventTrigger>();
        if (trigger == null)
            trigger = button.gameObject.AddComponent<EventTrigger>();

        if (trigger.triggers == null)
            trigger.triggers =
                new System.Collections.Generic.List<EventTrigger.Entry>();

        trigger.triggers.RemoveAll(entry =>
            entry.eventID == EventTriggerType.PointerEnter ||
            entry.eventID == EventTriggerType.PointerExit);

        EventTrigger.Entry enter = new EventTrigger.Entry
        {
            eventID = EventTriggerType.PointerEnter
        };
        enter.callback.AddListener(_ => SetHover(true, isCancel));
        trigger.triggers.Add(enter);

        EventTrigger.Entry exit = new EventTrigger.Entry
        {
            eventID = EventTriggerType.PointerExit
        };
        exit.callback.AddListener(_ => SetHover(false, isCancel));
        trigger.triggers.Add(exit);
    }

    private void SetHover(bool hovered, bool isCancel)
    {
        Image normalImage = isCancel ? cancelNormalImage : confirmNormalImage;
        Image hoverImage = isCancel ? cancelHoverImage : confirmHoverImage;
        TMP_Text label = isCancel ? cancelText : confirmText;

        Color normalImageColor = isCancel
            ? cancelNormalImageColor
            : confirmNormalImageColor;

        Color normalLabelColor = isCancel
            ? cancelNormalTextColor
            : confirmNormalTextColor;

        // Keep the normal Image component enabled so it continues
        // receiving pointer raycasts, but hide its visual while hovering.
        if (normalImage != null)
        {
            if (hovered)
            {
                Color transparent = normalImageColor;
                transparent.a = 0f;
                normalImage.color = transparent;
            }
            else
            {
                normalImage.color = normalImageColor;
            }
        }

        if (hoverImage != null)
            hoverImage.gameObject.SetActive(hovered);

        if (label != null)
            label.color = hovered ? hoverTextColor : normalLabelColor;
    }

    // Hiển thị thông báo chỉ có một nút ĐÓNG ở chính giữa,
    // sử dụng giao diện và hiệu ứng hover của nút HỦY.
    public void ShowInfo(string title, string message)
    {
        if (titleText != null)
            titleText.text = title;

        if (messageText != null)
            messageText.text = message;

        onCancel = null;
        onConfirm = null;

        // Dùng nút HỦY để giữ nguyên màu sắc, hình nền và hiệu ứng hover.
        if (cancelButton != null)
        {
            cancelButton.gameObject.SetActive(true);

            if (cancelText != null)
                cancelText.text = "ĐÓNG";

            // Đưa nút HỦY vào chính giữa popup.
            if (cancelButtonRect != null)
            {
                Vector2 centeredPosition = cancelButtonOriginalAnchoredPosition;
                centeredPosition.x = 0f;
                cancelButtonRect.anchoredPosition = centeredPosition;
            }

            cancelButton.onClick.RemoveAllListeners();
            cancelButton.onClick.AddListener(() =>
            {
                gameObject.SetActive(false);
            });
        }

        // Ẩn nút XÁC NHẬN, chỉ để lại một nút ĐÓNG.
        if (confirmButton != null)
            confirmButton.gameObject.SetActive(false);

        SetHover(false, true);
        SetHover(false, false);

        gameObject.SetActive(true);
    }

    public void Show(
        string title,
        string message,
        string cancelLabel,
        string confirmLabel,
        Action cancelAction,
        Action confirmAction)
    {
        // Khôi phục vị trí và trạng thái hai nút cho popup xác nhận thông thường.
        if (cancelButton != null)
        {
            cancelButton.gameObject.SetActive(true);

            if (cancelButtonRect != null && hasCachedCancelButtonPosition)
                cancelButtonRect.anchoredPosition = cancelButtonOriginalAnchoredPosition;
        }

        if (confirmButton != null)
            confirmButton.gameObject.SetActive(true);

        if (titleText != null)
            titleText.text = title;

        if (messageText != null)
            messageText.text = message;

        if (cancelText != null)
            cancelText.text = cancelLabel.ToUpperInvariant();

        if (confirmText != null)
            confirmText.text = confirmLabel.ToUpperInvariant();

        onCancel = cancelAction;
        onConfirm = confirmAction;

        if (cancelButton != null)
        {
            cancelButton.onClick.RemoveAllListeners();
            cancelButton.onClick.AddListener(HandleCancel);
        }

        if (confirmButton != null)
        {
            confirmButton.onClick.RemoveAllListeners();
            confirmButton.onClick.AddListener(HandleConfirm);
        }

        SetHover(false, true);
        SetHover(false, false);

        gameObject.SetActive(true);
    }

    private void HandleCancel()
    {
        onCancel?.Invoke();
        gameObject.SetActive(false);
    }

    private void HandleConfirm()
    {
        onConfirm?.Invoke();
        gameObject.SetActive(false);
    }

    private void OnDisable()
    {
        SetHover(false, true);
        SetHover(false, false);
    }
}
