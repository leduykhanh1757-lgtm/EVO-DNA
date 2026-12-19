
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using TMPro;

public class ButtonHoverStyle : MonoBehaviour,
    IPointerEnterHandler, IPointerExitHandler
{
    [Header("References")]
    [SerializeField] private Image buttonBackground;
    [SerializeField] private TMP_Text buttonText;

    [Header("Sprites")]
    [SerializeField] private Sprite normalSprite;
    [SerializeField] private Sprite hoverSprite;

    [Header("Text Colors")]
    [SerializeField] private Color normalTextColor = Color.white;
    [SerializeField] private Color hoverTextColor = Color.black;

    private string originalText;

    private void Awake()
    {
        if (buttonText != null)
            originalText = buttonText.text;

        ApplyNormalStyle();
    }

    private void OnEnable()
    {
        ApplyNormalStyle();
    }

    public void SetOriginalText(string newText)
    {
        originalText = newText ?? string.Empty;
        ApplyNormalStyle();
    }

    public TMP_Text ButtonText => buttonText;

    public void OnPointerEnter(PointerEventData eventData)
    {
        if (buttonBackground != null && hoverSprite != null)
            buttonBackground.sprite = hoverSprite;

        if (buttonText != null)
        {
            buttonText.color = hoverTextColor;
            buttonText.text = originalText.ToUpperInvariant();
            buttonText.fontStyle = FontStyles.Bold;
        }
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        ApplyNormalStyle();
    }

    private void ApplyNormalStyle()
    {
        if (buttonBackground != null && normalSprite != null)
            buttonBackground.sprite = normalSprite;

        if (buttonText != null)
        {
            buttonText.color = normalTextColor;
            buttonText.text = originalText;
            buttonText.fontStyle = FontStyles.Normal;
        }
    }
}
