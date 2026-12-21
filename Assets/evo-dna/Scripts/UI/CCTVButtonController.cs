
using UnityEngine;
using UnityEngine.UI;
using TMPro;

public class CCTVButtonController : MonoBehaviour
{
    [Header("Camera Buttons")]
    [SerializeField] private Button[] cameraButtons;

    [Header("Button Sprites")]
    [SerializeField] private Sprite normalSprite;   // Nền đen
    [SerializeField] private Sprite selectedSprite; // Nền xanh

    [Header("Text Colors")]
    [SerializeField] private Color normalTextColor = Color.white;
    [SerializeField] private Color selectedTextColor = Color.black;

    [Header("Default Camera")]
    [SerializeField] private int defaultSelectedIndex = 0;

    private Image[] buttonImages;
    private TMP_Text[] buttonTexts;
    private int currentSelectedIndex = -1;

    private void Awake()
    {
        int count = cameraButtons.Length;

        buttonImages = new Image[count];
        buttonTexts = new TMP_Text[count];

        for (int i = 0; i < count; i++)
        {
            int index = i;

            buttonImages[i] = cameraButtons[i].GetComponent<Image>();
            buttonTexts[i] = cameraButtons[i].GetComponentInChildren<TMP_Text>();

            cameraButtons[i].onClick.AddListener(() => SelectCamera(index));

            // Script tự quản lý sprite, không dùng Sprite Swap.
            cameraButtons[i].transition = Selectable.Transition.None;
        }

        SelectCamera(defaultSelectedIndex);
    }

    public void SelectCamera(int index)
    {
        if (index < 0 || index >= cameraButtons.Length)
            return;

        currentSelectedIndex = index;

        for (int i = 0; i < cameraButtons.Length; i++)
        {
            bool isSelected = (i == currentSelectedIndex);

            buttonImages[i].sprite = isSelected
                ? selectedSprite
                : normalSprite;

            buttonTexts[i].color = isSelected
                ? selectedTextColor
                : normalTextColor;
        }
    }
}
