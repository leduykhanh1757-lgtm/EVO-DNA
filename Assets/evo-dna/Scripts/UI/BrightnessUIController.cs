using UnityEngine;
using UnityEngine.UI;
using TMPro;
using EvoDNA.Systems;

public class BrightnessUIController : MonoBehaviour
{
    [Header("UI References")]
    [SerializeField] private Slider brightnessSlider;
    [SerializeField] private TMP_Text valueText;

    [Header("Settings Overlays - keep in SettingsCanvas")]
    [SerializeField] private Image darkOverlay;
    [SerializeField] private Image whiteOverlay;

    [Header("Overlay Strength")]
    [SerializeField, Range(0f, 1f)] private float maxDarkAlpha = 0.65f;
    [SerializeField, Range(0f, 1f)] private float maxLightAlpha = 0.25f;

    [Header("Gameplay Overlay")]
    [SerializeField] private bool createGameplayOverlay = true;
    [SerializeField] private int gameplayOverlaySortingOrder = -1;

    private Canvas gameplayCanvas;
    private Image gameplayDarkOverlay;
    private Image gameplayWhiteOverlay;
    private float lastKnownBrightness = -1f;
    private bool initialized;

    private void Start()
    {
        if (brightnessSlider == null)
        {
            Debug.LogError("[BrightnessUIController] Brightness Slider is not assigned.", this);
            return;
        }

        brightnessSlider.minValue = 0f;
        brightnessSlider.maxValue = 1f;
        brightnessSlider.onValueChanged.RemoveListener(UpdateBrightness);
        brightnessSlider.onValueChanged.AddListener(UpdateBrightness);

        if (darkOverlay != null) darkOverlay.raycastTarget = false;
        if (whiteOverlay != null) whiteOverlay.raycastTarget = false;

        if (createGameplayOverlay)
            CreateGameplayOverlays();

        initialized = true;
        SyncFromGameFlow(true);
    }

    private void OnEnable()
    {
        if (initialized)
            SyncFromGameFlow(true);
    }

    private void Update()
    {
        // ResetSettingsToDefault updates Slider with SetValueWithoutNotify,
        // so listen to the authoritative GameFlowManager value as well.
        SyncFromGameFlow(false);
    }

    private void OnDestroy()
    {
        if (brightnessSlider != null)
            brightnessSlider.onValueChanged.RemoveListener(UpdateBrightness);

        if (gameplayCanvas != null)
            Destroy(gameplayCanvas.gameObject);
    }

    private void SyncFromGameFlow(bool force)
    {
        if (GameFlowManager.Instance == null)
            return;

        float value = Mathf.Clamp01(GameFlowManager.Instance.Brightness);
        if (!force && Mathf.Abs(value - lastKnownBrightness) < 0.0001f)
            return;

        lastKnownBrightness = value;

        if (brightnessSlider != null && Mathf.Abs(brightnessSlider.value - value) > 0.0001f)
            brightnessSlider.SetValueWithoutNotify(value);

        if (valueText != null)
            valueText.text = Mathf.RoundToInt(value * 100f) + "%";

        ApplyOverlayColors(value);
    }

    private void UpdateBrightness(float value)
    {
        value = Mathf.Clamp01(value);
        lastKnownBrightness = value;

        if (valueText != null)
            valueText.text = Mathf.RoundToInt(value * 100f) + "%";

        ApplyOverlayColors(value);

        if (GameFlowManager.Instance != null)
            GameFlowManager.Instance.SetBrightness(value);
    }

    private void ApplyOverlayColors(float value)
    {
        float darkAlpha = Mathf.InverseLerp(0.5f, 0f, value) * maxDarkAlpha;
        float lightAlpha = Mathf.InverseLerp(0.5f, 1f, value) * maxLightAlpha;

        SetOverlayColor(darkOverlay, Color.black, darkAlpha);
        SetOverlayColor(whiteOverlay, Color.white, lightAlpha);
        SetOverlayColor(gameplayDarkOverlay, Color.black, darkAlpha);
        SetOverlayColor(gameplayWhiteOverlay, Color.white, lightAlpha);
    }

    private void SetOverlayColor(Image image, Color baseColor, float alpha)
    {
        if (image == null) return;
        image.raycastTarget = false;
        baseColor.a = alpha;
        image.color = baseColor;
    }

    private void CreateGameplayOverlays()
    {
        if (darkOverlay == null || whiteOverlay == null)
        {
            Debug.LogWarning("[BrightnessUIController] Assign both Settings Dark Overlay and White Overlay. Gameplay brightness overlay was not created.", this);
            return;
        }

        GameObject canvasObject = new GameObject(
            "GameplayBrightnessCanvas",
            typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));

        gameplayCanvas = canvasObject.GetComponent<Canvas>();
        gameplayCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
        gameplayCanvas.overrideSorting = true;
        gameplayCanvas.sortingOrder = gameplayOverlaySortingOrder;

        CanvasScaler scaler = canvasObject.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        gameplayDarkOverlay = CreateOverlayCopy(darkOverlay, canvasObject.transform, "GameplayDarkOverlay");
        gameplayWhiteOverlay = CreateOverlayCopy(whiteOverlay, canvasObject.transform, "GameplayWhiteOverlay");

        // The overlay is visual only and must never block gameplay input.
        if (gameplayDarkOverlay != null) gameplayDarkOverlay.raycastTarget = false;
        if (gameplayWhiteOverlay != null) gameplayWhiteOverlay.raycastTarget = false;
    }

    private Image CreateOverlayCopy(Image source, Transform parent, string objectName)
    {
        GameObject imageObject = new GameObject(objectName, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        imageObject.transform.SetParent(parent, false);

        RectTransform rect = imageObject.GetComponent<RectTransform>();
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
        rect.localScale = Vector3.one;

        Image copy = imageObject.GetComponent<Image>();
        copy.sprite = source.sprite;
        copy.material = source.material;
        copy.type = source.type;
        copy.preserveAspect = source.preserveAspect;
        copy.raycastTarget = false;
        copy.maskable = source.maskable;
        copy.color = source.color;
        return copy;
    }
}
