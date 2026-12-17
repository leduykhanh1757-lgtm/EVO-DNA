
using UnityEngine;
using UnityEngine.UI;

public class GameOverGlitchEffect : MonoBehaviour
{
    [Header("Image References")]
    [SerializeField] private Image titleImage;
    [SerializeField] private Image glitchImageA;
    [SerializeField] private Image glitchImageB;

    [Header("Glitch Settings")]
    [SerializeField] private float minInterval = 1.2f;
    [SerializeField] private float maxInterval = 3.5f;
    [SerializeField] private float glitchDuration = 0.12f;
    [SerializeField] private float maxOffset = 18f;
    [SerializeField] private float glitchAlpha = 0.55f;

    private RectTransform titleRect;
    private RectTransform glitchRectA;
    private RectTransform glitchRectB;

    private Vector2 originalPosition;
    private float timer;
    private float glitchTimer;
    private bool isGlitching;

    private Color originalTitleColor;

    private void Awake()
    {
        titleRect = titleImage.rectTransform;
        glitchRectA = glitchImageA.rectTransform;
        glitchRectB = glitchImageB.rectTransform;

        originalPosition = titleRect.anchoredPosition;
        originalTitleColor = titleImage.color;

        ResetGlitch();
        ScheduleNextGlitch();
    }

    private void Update()
    {
        // Dùng thời gian thực để hiệu ứng vẫn chạy khi game pause.
        float delta = Time.unscaledDeltaTime;

        if (!isGlitching)
        {
            timer -= delta;

            if (timer <= 0f)
                StartGlitch();

            return;
        }

        glitchTimer -= delta;

        // Thay đổi vị trí liên tục trong thời gian glitch.
        glitchRectA.anchoredPosition =
            originalPosition + new Vector2(
                Random.Range(-maxOffset, maxOffset),
                Random.Range(-3f, 3f));

        glitchRectB.anchoredPosition =
            originalPosition + new Vector2(
                Random.Range(-maxOffset, maxOffset),
                Random.Range(-3f, 3f));

        // Nhấp nháy nhẹ ảnh gốc.
        Color titleColor = originalTitleColor;
        titleColor.a = Random.value > 0.35f ? 1f : 0.65f;
        titleImage.color = titleColor;

        if (glitchTimer <= 0f)
        {
            ResetGlitch();
            ScheduleNextGlitch();
        }
    }

    private void StartGlitch()
    {
        isGlitching = true;
        glitchTimer = glitchDuration;

        glitchImageA.color = new Color(1f, 1f, 1f, glitchAlpha);
        glitchImageB.color = new Color(1f, 1f, 1f, glitchAlpha * 0.7f);
    }

    private void ResetGlitch()
    {
        isGlitching = false;

        glitchImageA.color = new Color(1f, 1f, 1f, 0f);
        glitchImageB.color = new Color(1f, 1f, 1f, 0f);

        glitchRectA.anchoredPosition = originalPosition;
        glitchRectB.anchoredPosition = originalPosition;

        titleRect.anchoredPosition = originalPosition;
        titleImage.color = originalTitleColor;
    }

    private void ScheduleNextGlitch()
    {
        timer = Random.Range(minInterval, maxInterval);
    }

    private void OnDisable()
    {
        if (titleImage == null)
            return;

        ResetGlitch();
    }
}
