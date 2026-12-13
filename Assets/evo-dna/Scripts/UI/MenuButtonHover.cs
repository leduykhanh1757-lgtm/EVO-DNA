
using UnityEngine;
using UnityEngine.EventSystems;
using TMPro;

public class MenuButtonHover : MonoBehaviour,
    IPointerEnterHandler, IPointerExitHandler
{
    [Header("References")]
    [SerializeField] private GameObject hoverBackground;
    [SerializeField] private TMP_Text buttonText;

    [Header("Text Colors")]
    [SerializeField] private Color normalColor = Color.white;
    [SerializeField] private Color hoverColor = Color.black;

    [Header("Hover Movement")]
    [SerializeField] private float hoverOffsetX = 25f;

    private RectTransform textRect;
    private Vector2 originalPosition;
    private FontStyles originalFontStyle;

    private void Awake()
    {
        if (buttonText == null)
            buttonText = GetComponentInChildren<TMP_Text>();

        textRect = buttonText.GetComponent<RectTransform>();

        originalPosition = textRect.anchoredPosition;
        originalFontStyle = buttonText.fontStyle;

        if (hoverBackground != null)
            hoverBackground.SetActive(false);

        buttonText.color = normalColor;
    }

    public void OnPointerEnter(PointerEventData eventData)
    {
        SetHover(true);
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        SetHover(false);
    }

    private void SetHover(bool isHovering)
    {
        // Show / hide turquoise background
        if (hoverBackground != null)
            hoverBackground.SetActive(isHovering);

        // Change text color
        buttonText.color = isHovering ? hoverColor : normalColor;

        // Change font weight
        buttonText.fontStyle = isHovering
            ? FontStyles.Bold
            : originalFontStyle;

        // Move text to the right
        textRect.anchoredPosition = originalPosition +
            (isHovering ? new Vector2(hoverOffsetX, 0) : Vector2.zero);
    }
}
