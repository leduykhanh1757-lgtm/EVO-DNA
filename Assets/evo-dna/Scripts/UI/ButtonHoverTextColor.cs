
using UnityEngine;
using UnityEngine.EventSystems;
using TMPro;

public class ButtonHoverTextColor : MonoBehaviour,
    IPointerEnterHandler, IPointerExitHandler
{
    [SerializeField] private TMP_Text buttonText;

    [SerializeField] private Color normalColor = Color.white;
    [SerializeField] private Color hoverColor = Color.black;

    private void Awake()
    {
        if (buttonText == null)
            buttonText = GetComponentInChildren<TMP_Text>();

        if (buttonText != null)
            buttonText.color = normalColor;
    }

    public void OnPointerEnter(PointerEventData eventData)
    {
        if (buttonText != null)
            buttonText.color = hoverColor;
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        if (buttonText != null)
            buttonText.color = normalColor;
    }
}
