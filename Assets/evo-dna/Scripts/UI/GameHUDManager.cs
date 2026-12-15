using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.Video;
#if UNITY_EDITOR
using UnityEditor;
#endif
using EvoDNA.AI;
using EvoDNA.Audio;
using EvoDNA.Player;
using EvoDNA.Systems;
using EvoDNA.Interaction;

namespace EvoDNA.UI
{
    /// <summary>
    /// Hệ thống UI tập trung duy nhất trên Canvas (GDD Mục 5 - Zero-GC):
    /// - Luồng màn hình: Main Menu, Pause Menu (Esc), Settings, Game Over.
    /// - HUD: Thanh máu & Stamina (dưới trái), Thanh hành trang 9 ô [1-9] (giữa dưới),
    ///   Vũ khí + Ô năng lực DNA [X] + Pin đèn pin (dưới phải), Mắt phát hiện & Thanh tiến trình (giữa),
    ///   Mục tiêu tự ẩn (trên trái), Nút Hướng dẫn & Túi đồ/Tài liệu (trên phải).
    /// - Popups: Đọc Tài liệu, Xác nhận ghi đè DNA, Mật mã, Giải đố Mạch Cầu Chì 5x5, Hướng dẫn.
    /// </summary>
    public class GameHUDManager : MonoBehaviour
    {
        private static GameHUDManager instance;

        public static bool HasInstance => instance != null;

        public static bool IsAnyOverlayPopupOpen =>
            CircuitPuzzleUI.IsPuzzleOpen ||
            SecurityCameraSystem.IsViewingCCTV ||
            (instance != null &&
             ((instance.inventoryPopupRoot != null && instance.inventoryPopupRoot.activeSelf) ||
              (instance.helpPopupRoot != null && instance.helpPopupRoot.activeSelf) ||
              (instance.documentViewerRoot != null && instance.documentViewerRoot.activeSelf) ||
              (instance.confirmDialogRoot != null && instance.confirmDialogRoot.activeSelf) ||
               (instance.resetSettingsConfirmPopupRoot != null && instance.resetSettingsConfirmPopupRoot.activeSelf) ||
               (instance.applySettingsSuccessPopupRoot != null && instance.applySettingsSuccessPopupRoot.activeSelf) ||
               (instance.exitConfirmPopupRoot != null && instance.exitConfirmPopupRoot.activeSelf) ||
               (instance.saveSlotsPopupRoot != null && instance.saveSlotsPopupRoot.activeSelf) ||
               (instance.cctvOverlayRoot != null && instance.cctvOverlayRoot.activeSelf)));

        public static GameHUDManager Instance
        {
            get
            {
                if (instance == null)
                {
                    GameHUDManager[] existing = FindObjectsByType<GameHUDManager>(FindObjectsSortMode.None);
                    for (int i = 0; i < existing.Length; i++)
                    {
                        if (existing[i] != null && existing[i].GetComponent<CharacterController>() == null && !existing[i].CompareTag("Player"))
                        {
                            instance = existing[i];
                            break;
                        }
                    }

                    if (instance == null)
                    {
                        GameObject go = new GameObject("GameHUD_CanvasManager");
                        instance = go.AddComponent<GameHUDManager>();
                    }
                }
                return instance;
            }
        }

        private Canvas hudCanvas;
        private RawImage bloodOverlayImage;
        private RawImage clawSlashOverlayImage;
        private Texture2D clawSlashTexture;
        private float clawSlashTimer;
        private float clawSlashDuration = 1.0f;
        private Image blackFadeImage;
        private float blackFadeTimer;
        private float blackFadeDuration;

        // Center Crosshair, Detection Eye, Action Progress, Prompt & Notifications
        private GameObject promptPanel;
        private Text promptText;
        private string lastPromptValue = string.Empty;

        private GameObject detectionEyePanel;
        private Text detectionEyeText;
        private Image detectionEyeBg;
        private int lastAlertLevel = -1;

        private GameObject actionProgressPanel;
        private Text actionProgressLabel;
        private Image actionProgressFill;

        private GameObject notificationPanel;
        private Text notificationText;
        private float notificationTimer;
        private string lastNotificationValue = string.Empty;

        // Bottom-Left: HP & Stamina Bars (GDD Table 5.1)
        private Image hpFillBar;
        private Text hpValueText;
        private Image staminaFillBar;
        private float cachedHpRatio = 1f;

        // Bottom-Center: Always-visible 9-Slot Hotbar [1-9] (GDD Table 5.1)
        private readonly Image[] hotbarSlotBgs = new Image[9];
        private readonly Image[] hotbarSlotIcons = new Image[9];
        // Hỗ trợ cả TextMeshProUGUI và Legacy Text trong UI thiết kế sẵn.
        private readonly Component[] hotbarSlotTexts = new Component[9];
        private readonly string[] hotbarSlotItemIds = new string[9];
        private bool usingSceneHotbar;

        [Serializable]
        private class HotbarIconMapping
        {
            public ItemCategory category;
            public Sprite sprite;
        }

        [Header("Hotbar Slot State Sprites")]
        [Tooltip("Sprite hiển thị khi ô không có vật phẩm.")]
        [SerializeField] private Sprite emptySlotSprite;
        [Tooltip("Sprite nền khi ô có vật phẩm nhưng chưa được chọn.")]
        [SerializeField] private Sprite occupiedSlotSprite;
        [Tooltip("Sprite nền khi ô đang được chọn.")]
        [SerializeField] private Sprite selectedSlotSprite;
        [Header("Hotbar Item Icons")]
        [Tooltip("Kéo Sprite tương ứng cho từng ItemCategory vào đây trong Inspector.")]
        [SerializeField] private HotbarIconMapping[] hotbarIconMappings;

        private readonly Vector2[] hotbarBgOriginalOffsetMin = new Vector2[9];
        private readonly Vector2[] hotbarBgOriginalOffsetMax = new Vector2[9];
        private readonly Vector2[] hotbarBgOriginalSizeDelta = new Vector2[9];

        // Bottom-Right: Weapon HUD, DNA Ability Slot [X], and Flashlight Battery HUD
        private GameObject weaponPanel;
        private Text weaponText;
        private string lastWeaponValue = string.Empty;

        private GameObject abilityPanel;
        private Image abilityBgImage;
        private Text abilityTitleText;
        private Text abilityStatusText;

        private GameObject batteryPanel;
        private readonly Image[] batteryBars = new Image[4];
        private Text batteryReserveText;
        private FlashlightBattery boundBattery;
        private FlashlightController boundFlashlight;
        private int lastBatteryBarCount = -1;
        private int lastReserveBatteryCount = -1;

        // Top-left Objective HUD
        private GameObject objectivePanel;
        private Text objectiveText;
        private string lastObjectiveValue = string.Empty;
        private float objectiveAutoHideTimer;

        // Top-right HUD buttons + Extended Inventory / Documents Popup
        private Text bagBadgeText;
        private GameObject inventoryPopupRoot;
        private GameObject itemsTabContainer;
        private GameObject docsTabContainer;
        private Image tabItemsBtnBg;
        private Image tabDocsBtnBg;
        private Text inventoryEmptyText;
        private Text docsEmptyText;
        private readonly List<GameObject> inventorySlotObjects = new List<GameObject>(10);
        private readonly List<Text> inventorySlotLabels = new List<Text>(10);
        private readonly List<string> inventorySlotItemIds = new List<string>(10);
        private readonly List<GameObject> docSlotObjects = new List<GameObject>(8);
        private readonly List<Text> docSlotLabels = new List<Text>(8);

        // Popups: Document Viewer, Confirm Dialog, Help Guide, Circuit Puzzle, Passcode
        private GameObject documentViewerRoot;
        private Text docViewerTitleText;
        private Text docViewerBodyText;

        private GameObject confirmDialogRoot;
        private Text confirmTitleText;
        private Text confirmBodyText;
        private Action onConfirmYes;
        private Action onConfirmNo;

        private GameObject helpPopupRoot;
        private CircuitPuzzleUI circuitPuzzleUI;

        // 3-Slot Save / Load Popup UI (GDD Sprint 2.1 - Main Menu Tiếp tục & Safe Room SR1/SR2)
        private GameObject saveSlotsPopupRoot;
        private Text saveSlotsTitleText;
        private Text saveSlotsSubtitleText;
        private readonly Text[] saveSlotInfoTexts = new Text[3];
        private readonly Text[] saveSlotActionBtnLabels = new Text[3];
        private readonly Button[] saveSlotActionButtons = new Button[3];
        private readonly GameObject[] saveSlotDeleteBtnObjs = new GameObject[3];
        private bool savePopupIsSavingMode;
        private string savePopupStationLabel = string.Empty;
        private GameObject sceneContinueButtonObj;

        // CĐ4 - Security CCTV Monitor Overlay (Sprint 3.2)
        private const int MaxCctvButtons = 6;
        private GameObject cctvOverlayRoot;
        private RawImage cctvFeedRawImage;
        private Text cctvCamTitleText;
        private Text cctvRecIndicatorText;
        private Text cctvStatusBannerText;
        private Image cctvStatusBannerBg;
        private readonly GameObject[] cctvCamBtnObjs = new GameObject[MaxCctvButtons];
        private readonly Image[] cctvCamBtnBgs = new Image[MaxCctvButtons];
        private readonly Text[] cctvCamBtnLabels = new Text[MaxCctvButtons];
        private Action<int> cctvOnSelectCamera;
        private Action cctvOnCloseRequested;

        // Game Flow Screens: Main Menu, Pause, Settings, Game Over
        private GameObject sceneMainMenuCanvas;
        private GameObject sceneSettingsCanvas;
        private GameObject gameplayHudRoot;
        private GameObject pauseMenuRoot;
        private GameObject newGameConfirmPopupRoot;
        private GameObject resetSettingsConfirmPopupRoot;
        private GameObject applySettingsSuccessPopupRoot;
        private GameObject exitConfirmPopupRoot;
        private bool exitPopupOpenedFromPauseMenu;

        [Header("Popup Prefabs")]
        [SerializeField] private GameObject popupTemplatePrefab;
        private GameObject gameOverRoot;
        private GameObject settingsRoot;
        private GameObject firstPauseMenuButton;
        private Texture2D pauseGradientTexture;
        private Sprite pauseHoverSprite;
        private Texture2D pauseHoverTexture;
        private Text settingsVolumeText;
        private Text settingsSensText;
        private Text settingsInvertText;
        private Text settingsQualityText;
        private Text settingsVSyncText;
        private readonly List<GameObject> settingsPageRoots = new List<GameObject>();
        private readonly List<GameObject> settingsCategoryButtons = new List<GameObject>();
        private readonly List<SettingsDynamicLabel> settingsDynamicLabels = new List<SettingsDynamicLabel>();
        private readonly List<Slider> settingsSliders = new List<Slider>();
        private readonly List<Func<float>> settingsSliderGetters = new List<Func<float>>();
        private Image settingsBrightnessOverlay;
        private int activeSettingsPage;
        private class SettingsDynamicLabel { public Text text; public Func<string> getter; }

        // Bound player references
        private FirstPersonController boundPlayer;
        private InventoryManager boundInventory;
        private InteractionRaycast boundInteraction;

        // Passcode Popup UI
        private GameObject passcodePopupRoot;
        private Text passcodeTitleText;
        private Text passcodeSubtitleText;
        private Image passcodeLedImage;
        private Text passcodeStatusText;
        private Text passcodeScreenText;
        private Action<char> onDigitClicked;
        private Action onClearClicked;
        private Action onSubmitClicked;
        private Action onCloseClicked;

        private Font defaultFont;
        private Texture2D bagIconTexture;

        private void Awake()
        {
            if (GetComponent<CharacterController>() != null || CompareTag("Player"))
            {
                Destroy(this);
                return;
            }

            if (instance != null && instance != this)
            {
                Destroy(gameObject);
                return;
            }

            instance = this;
            sceneMainMenuCanvas = FindMainMenuCanvas();
            sceneSettingsCanvas = FindSceneSettingsCanvas();
            if (sceneSettingsCanvas != null) sceneSettingsCanvas.SetActive(false);
            BuildHUDCanvas();
            BuildResetSettingsConfirmPopup();
            BindMainMenuSettingsButtons();
            BindSceneSettingsBackButton();
            BindSceneSettingsActionButtons();
        }

        private void OnEnable()
        {
            GameEvents.OnPlayerHealthChanged += HandleHealthChanged;
            GameEvents.OnPlayerStaminaChanged += HandleStaminaChanged;
        }

        private void OnDisable()
        {
            GameEvents.OnPlayerHealthChanged -= HandleHealthChanged;
            GameEvents.OnPlayerStaminaChanged -= HandleStaminaChanged;
        }

        private void OnDestroy()
        {
            if (bagIconTexture != null)
            {
                Destroy(bagIconTexture);
            }
            if (clawSlashTexture != null)
            {
                Destroy(clawSlashTexture);
            }
            if (pauseGradientTexture != null) Destroy(pauseGradientTexture);
            // Chỉ Destroy pauseHoverSprite khi nó là sprite tạo động từ pauseHoverTexture (không Destroy asset PNG gốc)
            if (pauseHoverTexture != null)
            {
                if (pauseHoverSprite != null) Destroy(pauseHoverSprite);
                Destroy(pauseHoverTexture);
            }
            if (instance == this)
            {
                instance = null;
            }
        }

        public void BindPlayerReferences(FirstPersonController fp, InventoryManager inv, InteractionRaycast inter)
        {
            boundPlayer = fp;
            boundInventory = inv;
            boundInteraction = inter;

            if (fp != null)
            {
                boundBattery = fp.GetComponent<FlashlightBattery>();
                boundFlashlight = fp.GetComponent<FlashlightController>();

                PlayerHealth ph = fp.GetComponent<PlayerHealth>();
                if (ph != null) HandleHealthChanged(ph.CurrentHealth, ph.MaxHealth);
                HandleStaminaChanged(fp.CurrentStamina, fp.MaxStamina);
            }

            RefreshInventoryUI(boundInventory);
            _ = QuestManager.Instance;
            _ = GameFlowManager.Instance;
        }

        private void Update()
        {
            // Vệt cào màn hình 1 giây khi trúng đòn của Quái Tàng Hình Infiltrator (Sprint 3.1)
            if (clawSlashTimer > 0f && clawSlashOverlayImage != null)
            {
                clawSlashTimer -= Time.unscaledDeltaTime;
                float ratio = clawSlashDuration > 0.01f ? Mathf.Clamp01(clawSlashTimer / clawSlashDuration) : 0f;
                clawSlashOverlayImage.color = new Color(1f, 1f, 1f, ratio * 0.92f);
                if (clawSlashTimer <= 0f)
                {
                    clawSlashOverlayImage.gameObject.SetActive(false);
                }
            }

            // Nhấp nháy chữ [REC] trên màn hình Camera CCTV (CĐ4)
            if (cctvOverlayRoot != null && cctvOverlayRoot.activeSelf && cctvRecIndicatorText != null)
            {
                bool blink = Mathf.FloorToInt(Time.unscaledTime * 2f) % 2 == 0;
                cctvRecIndicatorText.color = blink
                    ? new Color(1.0f, 0.22f, 0.20f, 1f)
                    : new Color(0.55f, 0.14f, 0.14f, 0.5f);
            }

            // Fade-to-black ngắn cho sự kiện ký sinh SB5
            if (blackFadeTimer > 0f && blackFadeImage != null)
            {
                blackFadeTimer -= Time.unscaledDeltaTime;
                float alpha = blackFadeDuration > 0.01f ? Mathf.Clamp01(blackFadeTimer / blackFadeDuration) : 0f;
                blackFadeImage.color = new Color(0f, 0f, 0f, alpha);
                if (blackFadeTimer <= 0f)
                {
                    blackFadeImage.gameObject.SetActive(false);
                }
            }

            if (notificationTimer > 0f)
            {
                notificationTimer -= Time.unscaledDeltaTime;
                if (notificationTimer <= 0f && notificationPanel != null && notificationPanel.activeSelf)
                {
                    notificationPanel.SetActive(false);
                    lastNotificationValue = string.Empty;
                }
            }

            if (objectiveAutoHideTimer > 0f)
            {
                objectiveAutoHideTimer -= Time.deltaTime;
                if (objectiveAutoHideTimer <= 0f)
                {
                    ClearObjectiveImmediate();
                }
            }

            // Nhấp nháy thanh máu đỏ khi HP <= 30 (GDD Bảng 5.1)
            if (hpFillBar != null && cachedHpRatio <= 0.30f && cachedHpRatio > 0f)
            {
                float pulse = 0.65f + Mathf.Sin(Time.unscaledTime * 7f) * 0.35f;
                hpFillBar.color = new Color(0.95f * pulse, 0.14f, 0.14f, 1f);
            }

            UpdateBatteryHUD();
            UpdateDetectionEyeHUD();
        }

        private void HandleHealthChanged(float currentHp, float maxHp)
        {
            if (hpFillBar == null || hpValueText == null) return;
            cachedHpRatio = maxHp > 0.01f ? Mathf.Clamp01(currentHp / maxHp) : 0f;
            hpFillBar.rectTransform.anchorMax = new Vector2(cachedHpRatio, 1f);
            hpValueText.text = $"HP  {Mathf.CeilToInt(currentHp)} / {Mathf.RoundToInt(maxHp)}";

            if (cachedHpRatio > 0.30f)
            {
                hpFillBar.color = cachedHpRatio > 0.6f
                    ? new Color(0.22f, 0.78f, 0.42f, 1f)
                    : new Color(0.92f, 0.62f, 0.18f, 1f);
            }
            else
            {
                hpFillBar.color = new Color(0.92f, 0.16f, 0.16f, 1f);
            }
        }

        private void HandleStaminaChanged(float currentStamina, float maxStamina)
        {
            if (staminaFillBar == null) return;
            float ratio = maxStamina > 0.01f ? Mathf.Clamp01(currentStamina / maxStamina) : 0f;
            staminaFillBar.rectTransform.anchorMax = new Vector2(ratio, 1f);
        }

        private void UpdateDetectionEyeHUD()
        {
            if (detectionEyePanel == null) return;
            if (GameFlowManager.IsGameplayBlocked)
            {
                if (detectionEyePanel.activeSelf) detectionEyePanel.SetActive(false);
                lastAlertLevel = -1;
                return;
            }

            int alert = MonsterAI.GetHighestAlertLevel();
            if (alert == lastAlertLevel) return;
            lastAlertLevel = alert;

            if (alert == 0)
            {
                detectionEyePanel.SetActive(false);
            }
            else if (alert == 1)
            {
                detectionEyePanel.SetActive(true);
                detectionEyeText.text = "( O )  QUÁI ĐANG NGHI NGỜ";
                detectionEyeText.color = new Color(0.95f, 0.96f, 0.98f, 0.92f);
                detectionEyeBg.color = new Color(0.08f, 0.10f, 0.14f, 0.72f);
            }
            else
            {
                detectionEyePanel.SetActive(true);
                detectionEyeText.text = "( ! )  BỊ PHÁT HIỆN — ĐANG TRUY ĐUỔI";
                detectionEyeText.color = new Color(1.0f, 0.32f, 0.28f, 1f);
                detectionEyeBg.color = new Color(0.26f, 0.04f, 0.05f, 0.86f);
            }
        }

        public void UpdateAbilityHUD(MonsterAbilityType ability, float cooldownRemaining, float totalCooldown, bool isCloaked)
        {
            if (abilityPanel == null || abilityTitleText == null || abilityStatusText == null) return;

            if (ability == MonsterAbilityType.None)
            {
                abilityTitleText.text = "NĂNG LỰC DNA [X]";
                abilityStatusText.text = "Trống (Giữ Chuột Trái 2s trên xác quái)";
                abilityStatusText.color = new Color(0.60f, 0.66f, 0.74f, 1f);
                abilityBgImage.color = new Color(0.06f, 0.08f, 0.12f, 0.78f);
                return;
            }

            string abName = ability == MonsterAbilityType.CrawlerDash ? "LƯỚT NHANH [X]" : "TÀNG HÌNH [X]";
            abilityTitleText.text = abName;

            if (isCloaked)
            {
                abilityStatusText.text = "ĐANG TÀNG HÌNH";
                abilityStatusText.color = new Color(0.55f, 0.92f, 1.0f, 1f);
                abilityBgImage.color = new Color(0.10f, 0.24f, 0.34f, 0.92f);
            }
            else if (cooldownRemaining > 0.05f)
            {
                abilityStatusText.text = $"HỒI CHIÊU: {Mathf.CeilToInt(cooldownRemaining)}s";
                abilityStatusText.color = new Color(0.75f, 0.75f, 0.78f, 1f);
                abilityBgImage.color = new Color(0.14f, 0.14f, 0.16f, 0.84f);
            }
            else
            {
                abilityStatusText.text = "SẴN SÀNG";
                abilityStatusText.color = new Color(0.38f, 0.98f, 0.56f, 1f);
                abilityBgImage.color = new Color(0.08f, 0.20f, 0.16f, 0.90f);
            }
        }

        public void SetActionProgress(bool visible, string label, float normalizedProgress)
        {
            if (actionProgressPanel == null) return;
            if (actionProgressPanel.activeSelf != visible)
            {
                actionProgressPanel.SetActive(visible);
            }

            if (visible)
            {
                actionProgressLabel.text = label;
                actionProgressFill.rectTransform.anchorMax = new Vector2(Mathf.Clamp01(normalizedProgress), 1f);
            }
        }

        public void TriggerBriefBlackFade(float durationSeconds = 1.2f)
        {
            if (blackFadeImage == null) return;
            blackFadeDuration = Mathf.Max(0.2f, durationSeconds);
            blackFadeTimer = blackFadeDuration;
            blackFadeImage.color = Color.black;
            blackFadeImage.gameObject.SetActive(true);
        }

        // =====================================================================
        // LUỒNG MÀN HÌNH (MAIN MENU / PAUSE / SETTINGS / GAME OVER)
        // =====================================================================

        public bool IsMainMenuVisible
        {
            get
            {
                if (sceneMainMenuCanvas == null) sceneMainMenuCanvas = FindMainMenuCanvas();
                return sceneMainMenuCanvas != null && sceneMainMenuCanvas.activeInHierarchy;
            }
        }

        private GameObject FindMainMenuCanvas()
        {
            GameObject found = GameObject.Find("MainMenuVideoCanvas");
            if (found != null) return found;

            // GameObject.Find bỏ qua object inactive; tìm lại trong scene để hỗ trợ mở Settings nhiều lần.
            Canvas[] canvases = Resources.FindObjectsOfTypeAll<Canvas>();
            for (int i = 0; i < canvases.Length; i++)
            {
                Canvas c = canvases[i];
                if (c == null || !c.gameObject.scene.IsValid()) continue;
                if (c.gameObject.name == "MainMenuVideoCanvas") return c.gameObject;
            }
            return null;
        }

        private GameObject FindSceneSettingsCanvas()
        {
            // SettingsCanvas là giao diện được thiết kế sẵn trong Scene, không dùng SettingsScreen dựng bằng code.
            Transform directChild = transform.Find("SettingsCanvas");
            if (directChild != null) return directChild.gameObject;

            GameObject found = GameObject.Find("SettingsCanvas");
            if (found != null) return found;

            Canvas[] canvases = Resources.FindObjectsOfTypeAll<Canvas>();
            for (int i = 0; i < canvases.Length; i++)
            {
                Canvas c = canvases[i];
                if (c == null || !c.gameObject.scene.IsValid()) continue;
                if (c.gameObject.name == "SettingsCanvas") return c.gameObject;
            }
            return null;
        }

        
        private void BindSceneSettingsBackButton()
        {
            if (sceneSettingsCanvas == null)
                sceneSettingsCanvas = FindSceneSettingsCanvas();

            if (sceneSettingsCanvas == null)
            {
                Debug.LogError("[GameHUDManager] Không tìm thấy SettingsCanvas trong Scene.", this);
                return;
            }

            // Đảm bảo các lớp ảnh phủ trang trí / độ sáng (Overlay / Effect / Vignette) không chắn chuột các nút trong SettingsCanvas
            Image[] allSettingsImages = sceneSettingsCanvas.GetComponentsInChildren<Image>(true);
            for (int i = 0; i < allSettingsImages.Length; i++)
            {
                Image img = allSettingsImages[i];
                if (img == null) continue;
                string imgName = img.gameObject.name.ToLowerInvariant();
                bool isDecorativeOverlay =
                    imgName.Contains("overlay") ||
                    imgName.Contains("effect") ||
                    imgName.Contains("vignette") ||
                    imgName.Contains("dark") ||
                    imgName.Contains("white") ||
                    imgName.Contains("frame");

                if (isDecorativeOverlay &&
                    img.GetComponent<Button>() == null &&
                    img.GetComponent<Slider>() == null &&
                    img.GetComponent<SettingsRowHoverEffect>() == null &&
                    img.GetComponent<SettingsCategoryItem>() == null)
                {
                    img.raycastTarget = false;
                }
            }

            Button[] buttons = sceneSettingsCanvas.GetComponentsInChildren<Button>(true);

            for (int i = 0; i < buttons.Length; i++)
            {
                Button button = buttons[i];
                if (button == null) continue;

                string buttonName = button.gameObject.name ?? string.Empty;

                // Chỉ nhận đúng tên nút Back, không nhận nhầm Background.
                bool isBackButton =
                    buttonName.Equals("SettingsBackButton", StringComparison.OrdinalIgnoreCase) ||
                    buttonName.Equals("BackButton", StringComparison.OrdinalIgnoreCase) ||
                    buttonName.Equals("Button_Back", StringComparison.OrdinalIgnoreCase) ||
                    buttonName.Equals("QuayLai", StringComparison.OrdinalIgnoreCase);

                if (isBackButton)
                {
                    button.onClick = new Button.ButtonClickedEvent();
                    button.onClick.AddListener(() =>
                    {
                        AudioManager.Instance.PlayUiClick();
                        GameFlowManager.Instance.CloseSettings();
                    });

                    Debug.Log($"[GameHUDManager] Bound Settings back button: {buttonName}", button);
                }
            }
        }


        
        private void BindMainMenuSettingsButtons()
        {
            if (sceneMainMenuCanvas == null)
                sceneMainMenuCanvas = FindMainMenuCanvas();

            if (sceneMainMenuCanvas == null) return;

            // Mở khóa nút Tiếp tục (Btn_Continue) khi đã có ít nhất 1 khe lưu JSON (SaveManager)
            Transform continueButtonTransform =
                FindChildRecursive(sceneMainMenuCanvas.transform, "Btn_Continue");
            if (continueButtonTransform != null)
            {
                sceneContinueButtonObj = continueButtonTransform.gameObject;
                Button contBtn = continueButtonTransform.GetComponent<Button>();
                if (contBtn != null)
                {
                    contBtn.onClick = new Button.ButtonClickedEvent();
                    contBtn.onClick.AddListener(() =>
                    {
                        AudioManager.Instance.PlayUiClick();
                        OpenSaveSlotsPopup(isSavingMode: false, stationLabel: string.Empty);
                    });
                }
                sceneContinueButtonObj.SetActive(SaveManager.Instance.HasAnySave());
            }

            Button[] buttons =
                sceneMainMenuCanvas.GetComponentsInChildren<Button>(true);

            for (int i = 0; i < buttons.Length; i++)
            {
                Button button = buttons[i];
                if (button == null) continue;

                string buttonName = button.gameObject.name ?? "";
                string labelText = GetComponentTextProperty(button.transform);

                bool isStartButton =
                    buttonName.IndexOf("start", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    buttonName.IndexOf("play", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    buttonName.IndexOf("batdau", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    labelText.IndexOf("bắt đầu", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    labelText.IndexOf("chơi mới", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    labelText.Trim().Equals("Start", StringComparison.OrdinalIgnoreCase);

                bool isSettingsButton =
                    buttonName.IndexOf("setting",
                        StringComparison.OrdinalIgnoreCase) >= 0 ||
                    buttonName.IndexOf("cài đặt",
                        StringComparison.OrdinalIgnoreCase) >= 0 ||
                    labelText.IndexOf("setting",
                        StringComparison.OrdinalIgnoreCase) >= 0 ||
                    labelText.IndexOf("cài đặt",
                        StringComparison.OrdinalIgnoreCase) >= 0;

                bool isExitButton =
                    buttonName.Equals("Btn_Exit",
                        StringComparison.OrdinalIgnoreCase) ||
                    buttonName.IndexOf("exit",
                        StringComparison.OrdinalIgnoreCase) >= 0 ||
                    labelText.Trim().Equals("Thoát",
                        StringComparison.OrdinalIgnoreCase);

                if (isStartButton)
                {
                    button.onClick = new Button.ButtonClickedEvent();
                    button.onClick.AddListener(() =>
                    {
                        AudioManager.Instance.PlayUiClick();
                        GameFlowManager.Instance.StartNewGame();
                    });
                    Debug.Log($"[GameHUDManager] Đã liên kết nút Bắt đầu game: {buttonName}", button);
                }

                if (isSettingsButton)
                {
                    button.onClick = new Button.ButtonClickedEvent();
                    button.onClick.AddListener(() =>
                    {
                        AudioManager.Instance.PlayUiClick();
                        OpenSettingsFromMainMenu();
                    });
                }

                if (isExitButton)
                {
                    // Xóa cả các sự kiện OnClick cũ được cấu hình trong Inspector
                    // để tránh Application.Quit() chạy đồng thời với Popup.
                    button.onClick = new Button.ButtonClickedEvent();
                    button.onClick.AddListener(() =>
                    {
                        AudioManager.Instance.PlayUiClick();
                        OpenExitConfirmPopup();
                    });

                    Debug.Log("[GameHUDManager] Đã liên kết nút Thoát Main Menu với Popup.");
                }
            }
        }


        private Transform FindChildRecursive(Transform parent, string targetName)
        {
            if (parent == null) return null;

            for (int i = 0; i < parent.childCount; i++)
            {
                Transform child = parent.GetChild(i);
                if (child.name.Equals(targetName, StringComparison.OrdinalIgnoreCase))
                    return child;

                Transform nested = FindChildRecursive(child, targetName);
                if (nested != null) return nested;
            }

            return null;
        }

        private string GetComponentTextProperty(Transform root)
        {
            Component[] components = root.GetComponentsInChildren<Component>(true);
            for (int i = 0; i < components.Length; i++)
            {
                Component component = components[i];
                if (component == null) continue;
                Type type = component.GetType();
                if (type.Name != "TextMeshProUGUI" && type.Name != "TMP_Text") continue;
                PropertyInfo textProperty = type.GetProperty("text", BindingFlags.Instance | BindingFlags.Public);
                if (textProperty != null)
                {
                    object value = textProperty.GetValue(component, null);
                    if (value is string text) return text;
                }
            }
            return string.Empty;
        }

        public void OpenSettingsFromMainMenu()
        {
            GameFlowManager.Instance.OpenSettings();
        }

        public void ShowFlowScreen(GameFlowState state)
        {
            if (sceneMainMenuCanvas == null) sceneMainMenuCanvas = FindMainMenuCanvas();
            if (sceneSettingsCanvas == null) sceneSettingsCanvas = FindSceneSettingsCanvas();

            bool showMainMenu = state == GameFlowState.MainMenu;
            bool showSettings = state == GameFlowState.Settings;
            bool showGameplayHud = state == GameFlowState.Playing;

            // Main Menu và Settings là hai màn hình riêng, không chồng lên nhau.
            if (sceneMainMenuCanvas != null)
            {
                sceneMainMenuCanvas.SetActive(showMainMenu);
                if (showMainMenu && sceneContinueButtonObj != null)
                {
                    sceneContinueButtonObj.SetActive(SaveManager.Instance.HasAnySave());
                }
            }

            SyncMainMenuVideoPlayback(showMainMenu);

            if (sceneSettingsCanvas != null)
            {
                sceneSettingsCanvas.SetActive(showSettings);
                if (showSettings) sceneSettingsCanvas.transform.SetAsLastSibling();
            }

            // Tắt SettingsScreen cũ dựng bằng code; chỉ dùng SettingsCanvas trong Scene.
            if (settingsRoot != null) settingsRoot.SetActive(false);

            // HUD gameplay chỉ tồn tại khi thực sự đang chơi. Main Menu, Settings, Pause và Game Over không có HUD.
            if (gameplayHudRoot != null) gameplayHudRoot.SetActive(showGameplayHud);

            if (pauseMenuRoot != null)
            {
                bool showPause = state == GameFlowState.Paused;
                pauseMenuRoot.SetActive(showPause);
                if (showPause && firstPauseMenuButton != null && EventSystem.current != null)
                    EventSystem.current.SetSelectedGameObject(firstPauseMenuButton);
            }

            if (gameOverRoot != null)
                gameOverRoot.SetActive(state == GameFlowState.GameOver);

            if (state == GameFlowState.MainMenu || state == GameFlowState.Settings || state == GameFlowState.Paused || state == GameFlowState.GameOver)
            {
                if (EventSystem.current != null) EventSystem.current.SetSelectedGameObject(null);
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }
        }

        private void SyncMainMenuVideoPlayback(bool shouldPlay)
        {
            VideoPlayer[] players = FindObjectsByType<VideoPlayer>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < players.Length; i++)
            {
                VideoPlayer vp = players[i];
                if (vp == null) continue;
                vp.timeUpdateMode = VideoTimeUpdateMode.UnscaledGameTime;
                vp.isLooping = true;
                if (shouldPlay)
                {
                    if (!vp.gameObject.activeSelf) vp.gameObject.SetActive(true);
                    if (!vp.isPlaying) vp.Play();
                }
                else if (vp.isPlaying)
                {
                    vp.Pause();
                }
            }
        }

        public void RefreshSettingsPanel(GameFlowManager flow)
        {
            if (flow == null) return;
            if (settingsVolumeText != null) settingsVolumeText.text = $"{Mathf.RoundToInt(flow.MasterVolume * 100f)}%";
            if (settingsSensText != null) settingsSensText.text = $"{Mathf.RoundToInt((flow.MouseSensitivity / 0.30f) * 100f)}%";
            if (settingsInvertText != null) settingsInvertText.text = flow.InvertMouseY ? "BẬT" : "TẮT";
            if (settingsQualityText != null)
            {
                string qName = (flow.QualityIndex >= 0 && flow.QualityIndex < QualitySettings.names.Length)
                    ? QualitySettings.names[flow.QualityIndex]
                    : "Medium";
                settingsQualityText.text = qName.ToUpperInvariant();
            }
            if (settingsVSyncText != null) settingsVSyncText.text = flow.VSyncEnabled ? "BẬT" : "TẮT";
            for (int i = 0; i < settingsDynamicLabels.Count; i++)
                if (settingsDynamicLabels[i].text != null && settingsDynamicLabels[i].getter != null)
                    settingsDynamicLabels[i].text.text = settingsDynamicLabels[i].getter();
            for (int i = 0; i < settingsSliders.Count; i++)
                if (settingsSliders[i] != null && settingsSliderGetters[i] != null)
                    settingsSliders[i].SetValueWithoutNotify(settingsSliderGetters[i]());
            if (settingsBrightnessOverlay != null)
                settingsBrightnessOverlay.color = new Color(0f, 0f, 0f, (1f - flow.Brightness) * 0.45f);
        }

        // =====================================================================
        // TÚI ĐỒ, TÀI LIỆU, HƯỚNG DẪN, XÁC NHẬN DNA & MẠCH CẦU CHÌ
        // =====================================================================

        public void ToggleInventoryPopup()
        {
            if (inventoryPopupRoot == null) return;

            bool willOpen = !inventoryPopupRoot.activeSelf;
            AudioManager.Instance.PlayUiBagOpen();
            if (willOpen)
            {
                HideSubPopupsOnly();
                if (boundInventory == null) boundInventory = FindFirstObjectByType<InventoryManager>();
                RefreshInventoryUI(boundInventory);
                SwitchInventoryTab(showDocuments: false);
                inventoryPopupRoot.SetActive(true);
                SetCursorAndPlayerLock(true);
            }
            else
            {
                inventoryPopupRoot.SetActive(false);
                SetCursorAndPlayerLock(false);
            }
        }

        public void ToggleHelpPopup()
        {
            if (helpPopupRoot == null) return;

            bool willOpen = !helpPopupRoot.activeSelf;
            if (willOpen)
            {
                HideSubPopupsOnly();
                helpPopupRoot.transform.SetAsLastSibling();
                helpPopupRoot.SetActive(true);
                SetCursorAndPlayerLock(true);
            }
            else
            {
                helpPopupRoot.SetActive(false);
                if (GameFlowManager.CurrentState == GameFlowState.Playing)
                {
                    SetCursorAndPlayerLock(false);
                }
            }
        }

        public void OpenDocumentViewer(string title, string bodyContent)
        {
            if (documentViewerRoot == null) return;
            HideSubPopupsOnly();
            docViewerTitleText.text = title.ToUpperInvariant();
            docViewerBodyText.text = bodyContent;
            documentViewerRoot.transform.SetAsLastSibling();
            documentViewerRoot.SetActive(true);
            AudioManager.Instance.PlayDocumentPageTurn();
            SetCursorAndPlayerLock(true);
        }

        public void OpenConfirmDialog(string title, string body, Action onConfirm, Action onCancel)
        {
            if (confirmDialogRoot == null) return;
            HideSubPopupsOnly();
            confirmTitleText.text = title;
            confirmBodyText.text = body;
            onConfirmYes = onConfirm;
            onConfirmNo = onCancel;
            confirmDialogRoot.transform.SetAsLastSibling();
            confirmDialogRoot.SetActive(true);
            SetCursorAndPlayerLock(true);
        }

        public void OpenCircuitPuzzle(string doorTitle, Action onSolved, Action onClosed)
        {
            HideSubPopupsOnly();

            if (circuitPuzzleUI == null)
            {
                circuitPuzzleUI = gameObject.AddComponent<CircuitPuzzleUI>();
                circuitPuzzleUI.Initialize(transform, defaultFont);
            }

            SetCursorAndPlayerLock(true);
            circuitPuzzleUI.Open(
                doorTitle,
                onSolved: () =>
                {
                    SetCursorAndPlayerLock(false);
                    onSolved?.Invoke();
                },
                onClosed: () =>
                {
                    SetCursorAndPlayerLock(false);
                    onClosed?.Invoke();
                });
        }

        public void OpenSaveSlotsPopup(bool isSavingMode, string stationLabel)
        {
            if (saveSlotsPopupRoot == null) return;
            HideSubPopupsOnly();

            savePopupIsSavingMode = isSavingMode;
            savePopupStationLabel = string.IsNullOrWhiteSpace(stationLabel) ? "Safe Room" : stationLabel;
            saveSlotsTitleText.text = isSavingMode ? "LƯU TIẾN TRÌNH (3 KHE LƯU)" : "TẢI TIẾN TRÌNH — TIẾP TỤC";
            saveSlotsSubtitleText.text = isSavingMode
                ? $"Chọn khe lưu để ghi lại toàn bộ tiến trình tại {savePopupStationLabel}"
                : "Chọn khe lưu bạn muốn tiếp tục chơi (tự động khôi phục cửa, quái & vật phẩm)";

            RefreshSaveSlotsPopup();
            saveSlotsPopupRoot.transform.SetAsLastSibling();
            saveSlotsPopupRoot.SetActive(true);

            if (GameFlowManager.CurrentState == GameFlowState.Playing)
            {
                SetCursorAndPlayerLock(true);
            }
            else
            {
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
            }
        }

        private void RefreshSaveSlotsPopup()
        {
            for (int i = 0; i < SaveManager.MaxSlots; i++)
            {
                int slotNum = i + 1;
                SaveSlotSummary summary = SaveManager.Instance.GetSlotSummary(slotNum);
                if (saveSlotInfoTexts[i] != null)
                {
                    if (summary.exists)
                    {
                        saveSlotInfoTexts[i].text =
                            $"KHE {slotNum}  —  {summary.checkpointLabel}\n" +
                            $"Lưu lúc: {summary.savedTimestamp}   |   Thời gian chơi: {SaveManager.FormatPlayTime(summary.playTimeSeconds)}";
                        saveSlotInfoTexts[i].color = new Color(0.92f, 0.97f, 1f, 1f);
                    }
                    else
                    {
                        saveSlotInfoTexts[i].text = $"KHE {slotNum}  —  [ TRỐNG ]\nChưa có dữ liệu lưu trữ";
                        saveSlotInfoTexts[i].color = new Color(0.56f, 0.64f, 0.72f, 1f);
                    }
                }

                if (saveSlotActionBtnLabels[i] != null)
                {
                    saveSlotActionBtnLabels[i].text = savePopupIsSavingMode
                        ? (summary.exists ? "GHI ĐÈ" : "LƯU MỚI")
                        : "TẢI";
                }

                if (saveSlotActionButtons[i] != null)
                {
                    saveSlotActionButtons[i].interactable = savePopupIsSavingMode || summary.exists;
                }

                if (saveSlotDeleteBtnObjs[i] != null)
                {
                    saveSlotDeleteBtnObjs[i].SetActive(summary.exists);
                }
            }

            if (sceneContinueButtonObj != null)
            {
                sceneContinueButtonObj.SetActive(SaveManager.Instance.HasAnySave());
            }
        }

        private void HandleSaveSlotAction(int slotIndex)
        {
            if (savePopupIsSavingMode)
            {
                FirstPersonController fp = boundPlayer != null ? boundPlayer : FindFirstObjectByType<FirstPersonController>();
                if (fp != null)
                {
                    SaveManager.Instance.SetActiveSlot(slotIndex);
                    PlayerHealth ph = fp.GetComponent<PlayerHealth>();
                    if (ph != null)
                    {
                        ph.SaveCheckpoint(fp.transform.position, fp.transform.rotation, savePopupStationLabel, notify: false);
                    }
                }
                SaveManager.Instance.SaveToSlot(slotIndex, savePopupStationLabel, notifyUser: true);
                RefreshSaveSlotsPopup();
                CloseAllOverlayPopups();
            }
            else
            {
                if (!SaveManager.Instance.SlotExists(slotIndex)) return;
                CloseAllOverlayPopups();
                GameFlowManager.Instance.LoadGameFromSlot(slotIndex);
            }
        }

        private void HandleDeleteSaveSlot(int slotIndex)
        {
            if (SaveManager.Instance.DeleteSlot(slotIndex))
            {
                ShowNotification($"Đã xóa Khe lưu {slotIndex}.", 1.8f);
                RefreshSaveSlotsPopup();
            }
        }

        private void HideSubPopupsOnly()
        {
            if (inventoryPopupRoot != null) inventoryPopupRoot.SetActive(false);
            if (helpPopupRoot != null) helpPopupRoot.SetActive(false);
            if (documentViewerRoot != null) documentViewerRoot.SetActive(false);
            if (confirmDialogRoot != null) confirmDialogRoot.SetActive(false);
            if (resetSettingsConfirmPopupRoot != null) resetSettingsConfirmPopupRoot.SetActive(false);
            if (exitConfirmPopupRoot != null) exitConfirmPopupRoot.SetActive(false);
            if (saveSlotsPopupRoot != null) saveSlotsPopupRoot.SetActive(false);
            if (cctvOverlayRoot != null) cctvOverlayRoot.SetActive(false);
        }

        public void CloseAllOverlayPopups()
        {
            if (SecurityCameraSystem.IsViewingCCTV && SecurityCameraSystem.ActiveInstance != null)
            {
                SecurityCameraSystem.ActiveInstance.CloseMonitor();
            }

            HideSubPopupsOnly();
            if (circuitPuzzleUI != null && CircuitPuzzleUI.IsPuzzleOpen)
            {
                circuitPuzzleUI.Close(invokeClosedCallback: false);
            }

            if (GameFlowManager.CurrentState == GameFlowState.Playing)
            {
                SetCursorAndPlayerLock(false);
            }
        }

        public void ShowInfiltratorClawMarks(float duration = 1.0f)
        {
            if (clawSlashOverlayImage == null) return;
            clawSlashDuration = Mathf.Max(0.25f, duration);
            clawSlashTimer = clawSlashDuration;
            clawSlashOverlayImage.color = new Color(1f, 1f, 1f, 0.92f);
            clawSlashOverlayImage.gameObject.SetActive(true);
        }

        public void OpenCctvOverlay(
            RenderTexture feedTexture,
            string[] cameraLabels,
            int activeIndex,
            Action<int> onSelectCamera,
            Action onCloseRequested)
        {
            if (cctvOverlayRoot == null) return;

            HideSubPopupsOnly();
            cctvOnSelectCamera = onSelectCamera;
            cctvOnCloseRequested = onCloseRequested;

            if (cctvFeedRawImage != null)
            {
                cctvFeedRawImage.texture = feedTexture;
            }

            int camCount = cameraLabels != null ? Mathf.Min(cameraLabels.Length, MaxCctvButtons) : 0;
            for (int i = 0; i < MaxCctvButtons; i++)
            {
                if (cctvCamBtnObjs[i] == null) continue;
                bool active = i < camCount;
                cctvCamBtnObjs[i].SetActive(active);
                if (active && cctvCamBtnLabels[i] != null)
                {
                    cctvCamBtnLabels[i].text = $"CAM-0{i + 1}";
                }
            }

            cctvOverlayRoot.SetActive(true);
            SetInteractPrompt(string.Empty);
            SetCursorAndPlayerLock(true);
        }

        public void UpdateCctvOverlayStatus(int activeIndex, string cameraLabel, string statusText, bool hasAlert)
        {
            if (cctvOverlayRoot == null || !cctvOverlayRoot.activeSelf) return;

            if (cctvCamTitleText != null)
            {
                cctvCamTitleText.text = cameraLabel;
            }
            if (cctvStatusBannerText != null)
            {
                cctvStatusBannerText.text = statusText;
                cctvStatusBannerText.color = hasAlert
                    ? new Color(1.0f, 0.36f, 0.32f, 1f)
                    : new Color(0.42f, 0.96f, 0.72f, 1f);
            }
            if (cctvStatusBannerBg != null)
            {
                cctvStatusBannerBg.color = hasAlert
                    ? new Color(0.28f, 0.05f, 0.06f, 0.92f)
                    : new Color(0.05f, 0.16f, 0.14f, 0.88f);
            }

            for (int i = 0; i < MaxCctvButtons; i++)
            {
                if (cctvCamBtnBgs[i] == null) continue;
                cctvCamBtnBgs[i].color = (i == activeIndex)
                    ? new Color(0.14f, 0.56f, 0.62f, 1f)
                    : new Color(0.10f, 0.15f, 0.20f, 0.95f);
            }
        }

        public void CloseCctvOverlay()
        {
            if (cctvOverlayRoot != null)
            {
                cctvOverlayRoot.SetActive(false);
            }
            cctvOnSelectCamera = null;
            cctvOnCloseRequested = null;

            if (GameFlowManager.CurrentState == GameFlowState.Playing)
            {
                SetCursorAndPlayerLock(false);
            }
        }

        private void SetCursorAndPlayerLock(bool lockedForUI)
        {
            if (boundPlayer == null) boundPlayer = FindFirstObjectByType<FirstPersonController>();
            if (boundPlayer != null)
            {
                boundPlayer.SetHiddenState(boundPlayer.IsHidden, lockedForUI);
            }

            Cursor.lockState = lockedForUI ? CursorLockMode.None : CursorLockMode.Locked;
            Cursor.visible = lockedForUI;
        }

        private void SwitchInventoryTab(bool showDocuments)
        {
            if (itemsTabContainer != null) itemsTabContainer.SetActive(!showDocuments);
            if (docsTabContainer != null) docsTabContainer.SetActive(showDocuments);

            if (tabItemsBtnBg != null) tabItemsBtnBg.color = !showDocuments ? new Color(0.16f, 0.48f, 0.56f, 1f) : new Color(0.12f, 0.16f, 0.22f, 1f);
            if (tabDocsBtnBg != null) tabDocsBtnBg.color = showDocuments ? new Color(0.16f, 0.48f, 0.56f, 1f) : new Color(0.12f, 0.16f, 0.22f, 1f);
        }

        public void RefreshInventoryUI(InventoryManager inv)
        {
            if (inv != null) boundInventory = inv;

            int totalCount = boundInventory != null ? boundInventory.TotalItemCount : 0;
            if (bagBadgeText != null)
            {
                bagBadgeText.text = totalCount.ToString();
            }

            IReadOnlyList<InventoryEntry> entries = boundInventory != null ? boundInventory.Items : null;
            int count = entries != null ? entries.Count : 0;
            int selectedIdx = boundInventory != null ? boundInventory.SelectedHotbarIndex : -1;

            // 1. Cập nhật Hotbar 9 ô: Empty / Occupied / Selected.
            for (int i = 0; i < 9; i++)
            {
                if (hotbarSlotBgs[i] == null) continue;

                bool hasItem = entries != null && i < count && entries[i].count > 0;
                bool isSelected = i == selectedIdx;

                // Trạng thái được ưu tiên: Selected > Occupied > Empty.
                Sprite stateSprite = isSelected
                    ? selectedSlotSprite
                    : (hasItem ? occupiedSlotSprite : emptySlotSprite);

                if (stateSprite != null)
                    hotbarSlotBgs[i].sprite = stateSprite;

                hotbarSlotBgs[i].type = Image.Type.Simple;
                hotbarSlotBgs[i].preserveAspect = true;
                hotbarSlotBgs[i].color = Color.white;

                ApplyHotbarSlotBackgroundSize(i, isSelected);

                if (hasItem)
                {
                    InventoryEntry entry = entries[i];
                    hotbarSlotItemIds[i] = entry.itemId;

                    // Chỉ hiển thị số lượng, tuyệt đối không hiển thị tên vật phẩm.
                    SetHotbarText(i, entry.count.ToString());

                    if (hotbarSlotIcons[i] != null)
                    {
                        Sprite itemSprite = GetHotbarIcon(entry.category);
                        hotbarSlotIcons[i].sprite = itemSprite;
                        hotbarSlotIcons[i].preserveAspect = true;
                        hotbarSlotIcons[i].raycastTarget = false;
                        hotbarSlotIcons[i].gameObject.SetActive(itemSprite != null);
                    }
                }
                else
                {
                    hotbarSlotItemIds[i] = string.Empty;
                    SetHotbarText(i, string.Empty);

                    if (hotbarSlotIcons[i] != null)
                        hotbarSlotIcons[i].gameObject.SetActive(false);
                }
            }

            // 2. Cập nhật Popup Túi Đồ mở rộng [Tab]
            if (inventoryEmptyText != null)
            {
                inventoryEmptyText.gameObject.SetActive(count == 0);
            }

            for (int i = 0; i < inventorySlotObjects.Count; i++)
            {
                if (i < count)
                {
                    InventoryEntry entry = entries[i];
                    inventorySlotObjects[i].SetActive(true);
                    inventorySlotItemIds[i] = entry.itemId;

                    string actionHint;
                    if (entry.category == ItemCategory.Medkit) actionHint = "[DÙNG +50 HP]";
                    else if (entry.category == ItemCategory.Bandage) actionHint = "[DÙNG +25 HP]";
                    else if (entry.category == ItemCategory.USB) actionHint = "[ĐỌC DỮ LIỆU]";
                    else if (entry.category == ItemCategory.Flashlight) actionHint = "[Q: Đèn | V: UV]";
                    else if (entry.category == ItemCategory.Knife) actionHint = "[RÚT / CẤT DAO]";
                    else if (entry.category == ItemCategory.Handgun) actionHint = "[F: RÚT / CẤT SÚNG]";
                    else if (entry.category == ItemCategory.Fuse) actionHint = "[E: GẮN CỬA ĐIỆN]";
                    else if (entry.category == ItemCategory.Battery) actionHint = "[PIN TỰ LẮP]";
                    else if (boundInventory != null && boundInventory.HasStoredPropInstance(entry.itemId)) actionHint = "[LẤY RA TAY]";
                    else actionHint = "[Vật phẩm]";

                    inventorySlotLabels[i].text = $"[{i + 1}]  {entry.displayName}  x{entry.count}     {actionHint}";
                }
                else
                {
                    inventorySlotObjects[i].SetActive(false);
                    inventorySlotItemIds[i] = string.Empty;
                }
            }

            // 3. Cập nhật tab "Tài liệu" (Documents - không chiếm 9 ô chính)
            IReadOnlyList<CollectedDocument> docs = boundInventory != null ? boundInventory.Documents : null;
            int docCount = docs != null ? docs.Count : 0;
            if (docsEmptyText != null) docsEmptyText.gameObject.SetActive(docCount == 0);

            for (int i = 0; i < docSlotObjects.Count; i++)
            {
                if (i < docCount)
                {
                    docSlotObjects[i].SetActive(true);
                    docSlotLabels[i].text = $"[{i + 1}]  {docs[i].title}   [Bấm để đọc lại]";
                }
                else
                {
                    docSlotObjects[i].SetActive(false);
                }
            }
        }

        public void HandleInventorySlotClicked(int slotIndex)
        {
            if (boundInventory == null || slotIndex < 0 || slotIndex >= 9) return;

            string id = hotbarSlotItemIds[slotIndex];
            if (string.IsNullOrEmpty(id)) return;

            if (boundInventory.TryUseItemFromBag(id, out DraggableProp retrievedProp))
            {
                RefreshInventoryUI(boundInventory);
                PlayerHealth ph = boundPlayer != null ? boundPlayer.GetComponent<PlayerHealth>() : null;
                if (retrievedProp != null)
                {
                    CloseAllOverlayPopups();
                    if (boundInteraction == null) boundInteraction = FindFirstObjectByType<InteractionRaycast>();
                    if (boundInteraction != null)
                    {
                        boundInteraction.EquipCarriedPropFromBag(retrievedProp);
                    }
                }
                else if (ph != null && ph.IsHealing && inventoryPopupRoot != null && inventoryPopupRoot.activeSelf)
                {
                    CloseAllOverlayPopups();
                }
            }
        }

        private void HandleDocumentSlotClicked(int docIndex)
        {
            if (boundInventory == null || docIndex < 0 || docIndex >= boundInventory.Documents.Count) return;
            CollectedDocument doc = boundInventory.Documents[docIndex];
            OpenDocumentViewer(doc.title, doc.content);
        }

        // =====================================================================
        // HUD CƠ BẢN (MỤC TIÊU, PROMPT, THÔNG BÁO, VŨ KHÍ, MÁU, MẬT MÃ)
        // =====================================================================

        public void SetObjectiveText(string newObjective)
        {
            if (objectivePanel == null || objectiveText == null) return;

            objectiveAutoHideTimer = 0f;
            bool show = !string.IsNullOrEmpty(newObjective);
            if (objectivePanel.activeSelf != show) objectivePanel.SetActive(show);

            if (show)
            {
                objectiveText.color = new Color(0.92f, 0.96f, 1f, 1f);
                if (!string.Equals(lastObjectiveValue, newObjective, StringComparison.Ordinal))
                {
                    lastObjectiveValue = newObjective;
                    objectiveText.text = newObjective;
                }
            }
            else
            {
                lastObjectiveValue = string.Empty;
            }
        }

        public void CompleteAndHideObjective(string completedText, float hideDelaySeconds = 2.5f)
        {
            if (objectivePanel == null || objectiveText == null) return;

            if (string.IsNullOrEmpty(completedText))
            {
                ClearObjectiveImmediate();
                return;
            }

            objectivePanel.SetActive(true);
            objectiveText.color = new Color(0.42f, 0.96f, 0.58f, 1f);
            objectiveText.text = completedText;
            lastObjectiveValue = completedText;
            objectiveAutoHideTimer = Mathf.Max(0.4f, hideDelaySeconds);
        }

        public void ClearObjectiveImmediate()
        {
            objectiveAutoHideTimer = 0f;
            lastObjectiveValue = string.Empty;
            if (objectivePanel != null && objectivePanel.activeSelf)
            {
                objectivePanel.SetActive(false);
            }
        }

        public void SetInteractPrompt(string prompt)
        {
            if (promptPanel == null) return;

            bool shouldShow = !string.IsNullOrEmpty(prompt);
            if (promptPanel.activeSelf != shouldShow) promptPanel.SetActive(shouldShow);

            if (shouldShow && !string.Equals(lastPromptValue, prompt, StringComparison.Ordinal))
            {
                lastPromptValue = prompt;
                promptText.text = prompt;
            }
        }

        public void ShowNotification(string message, float duration = 2.2f)
        {
            if (notificationPanel == null || string.IsNullOrEmpty(message)) return;

            notificationTimer = duration;
            if (!notificationPanel.activeSelf) notificationPanel.SetActive(true);

            if (!string.Equals(lastNotificationValue, message, StringComparison.Ordinal))
            {
                lastNotificationValue = message;
                notificationText.text = message;
            }
        }

        public void SetWeaponHUD(bool visible, string statusText)
        {
            if (weaponPanel == null) return;

            if (weaponPanel.activeSelf != visible) weaponPanel.SetActive(visible);

            if (visible && !string.Equals(lastWeaponValue, statusText, StringComparison.Ordinal))
            {
                lastWeaponValue = statusText;
                weaponText.text = statusText;
            }
        }

        public void SetBloodOverlay(Texture2D bloodTexture, float alpha)
        {
            if (bloodOverlayImage == null) return;

            if (bloodTexture != null && bloodOverlayImage.texture != bloodTexture)
            {
                bloodOverlayImage.texture = bloodTexture;
            }

            bool show = alpha > 0.005f;
            if (bloodOverlayImage.gameObject.activeSelf != show)
            {
                bloodOverlayImage.gameObject.SetActive(show);
            }

            if (show)
            {
                bloodOverlayImage.color = new Color(1f, 1f, 1f, Mathf.Clamp01(alpha));
            }
        }

        public void OpenPasscodePopup(string doorTitle, Action<char> digitCallback, Action clearCallback, Action submitCallback, Action closeCallback)
        {
            if (passcodePopupRoot == null) return;

            onDigitClicked = digitCallback;
            onClearClicked = clearCallback;
            onSubmitClicked = submitCallback;
            onCloseClicked = closeCallback;

            passcodeTitleText.text = "BẢNG KHÓA AN NINH";
            if (passcodeSubtitleText != null)
            {
                passcodeSubtitleText.text = string.IsNullOrWhiteSpace(doorTitle) ? "CỬA PHÒNG LAB" : doorTitle.ToUpperInvariant();
            }
            UpdatePasscodeDisplay(string.Empty, "NHẬP MẬT MÃ 5 CHỮ SỐ ĐỂ MỞ CỬA", new Color(0.65f, 0.90f, 0.98f, 1f));
            passcodePopupRoot.transform.SetAsLastSibling();
            passcodePopupRoot.SetActive(true);
        }

        public void UpdatePasscodeDisplay(string currentCode, string statusMsg, Color statusColor)
        {
            if (passcodePopupRoot == null) return;

            passcodeScreenText.text = FormatPasscodeScreen(currentCode);
            passcodeStatusText.text = statusMsg;
            passcodeStatusText.color = statusColor;
            if (passcodeLedImage != null)
            {
                passcodeLedImage.color = statusColor;
            }
        }

        private static string FormatPasscodeScreen(string rawCode)
        {
            const int slotCount = 5;
            string code = rawCode ?? string.Empty;
            int totalSlots = Mathf.Max(slotCount, code.Length);
            char[] buffer = new char[totalSlots * 3 - 2];
            int idx = 0;
            for (int i = 0; i < totalSlots; i++)
            {
                if (i > 0)
                {
                    buffer[idx++] = ' ';
                    buffer[idx++] = ' ';
                }
                buffer[idx++] = i < code.Length ? code[i] : '-';
            }
            return new string(buffer, 0, idx);
        }

        public void ClosePasscodePopup()
        {
            if (passcodePopupRoot != null && passcodePopupRoot.activeSelf)
            {
                passcodePopupRoot.SetActive(false);
            }
        }

        // =====================================================================
        // KHỞI TẠO CANVAS UI TẬP TRUNG
        // =====================================================================

        private void BuildHUDCanvas()
        {
            defaultFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (defaultFont == null) defaultFont = Resources.GetBuiltinResource<Font>("Arial.ttf");

            if (FindFirstObjectByType<EventSystem>() == null)
            {
                GameObject esObj = new GameObject("EventSystem");
                esObj.transform.SetParent(transform, false);
                esObj.AddComponent<EventSystem>();
                esObj.AddComponent<InputSystemUIInputModule>();
            }

            hudCanvas = gameObject.AddComponent<Canvas>();
            hudCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
            hudCanvas.overrideSorting = true;
            hudCanvas.sortingOrder = 32000;

            CanvasScaler scaler = gameObject.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            gameObject.AddComponent<GraphicRaycaster>();

            // 1. Hiệu ứng Máu đỏ toàn màn hình
            GameObject bloodObj = new GameObject("BloodOverlay");
            bloodObj.transform.SetParent(transform, false);
            RectTransform bloodRt = bloodObj.AddComponent<RectTransform>();
            bloodRt.anchorMin = Vector2.zero;
            bloodRt.anchorMax = Vector2.one;
            bloodRt.offsetMin = Vector2.zero;
            bloodRt.offsetMax = Vector2.zero;
            bloodOverlayImage = bloodObj.AddComponent<RawImage>();
            bloodOverlayImage.raycastTarget = false;
            bloodObj.SetActive(false);

            // 2. Tâm ngắm giữa màn hình
            GameObject crossObj = new GameObject("Crosshair");
            crossObj.transform.SetParent(transform, false);
            RectTransform crossRt = crossObj.AddComponent<RectTransform>();
            crossRt.anchorMin = new Vector2(0.5f, 0.5f);
            crossRt.anchorMax = new Vector2(0.5f, 0.5f);
            crossRt.sizeDelta = new Vector2(6f, 6f);
            Image crossImg = crossObj.AddComponent<Image>();
            crossImg.color = Color.white;
            crossImg.raycastTarget = false;

            // 2B. Chỉ báo Mắt phát hiện phía trên tâm ngắm (GDD Bảng 5.1)
            detectionEyePanel = CreatePanel("DetectionEyeHUD", transform, new Vector2(0.5f, 0.5f), new Vector2(0f, 52f), new Vector2(360f, 34f), new Color(0.08f, 0.1f, 0.14f, 0.78f));
            detectionEyeBg = detectionEyePanel.GetComponent<Image>();
            detectionEyeBg.raycastTarget = false;
            detectionEyeText = CreateText("EyeText", detectionEyePanel.transform, string.Empty, 16, Color.white, TextAnchor.MiddleCenter);
            detectionEyePanel.SetActive(false);

            // 2C. Thanh tiến trình hành động (Hấp thụ DNA 2s / Hồi máu 1.5s-3s)
            actionProgressPanel = CreatePanel("ActionProgressHUD", transform, new Vector2(0.5f, 0.5f), new Vector2(0f, -125f), new Vector2(380f, 44f), new Color(0.05f, 0.08f, 0.12f, 0.90f));
            actionProgressPanel.GetComponent<Image>().raycastTarget = false;
            actionProgressLabel = CreateText("ProgLabel", actionProgressPanel.transform, string.Empty, 15, new Color(0.95f, 0.96f, 1f, 1f), TextAnchor.UpperCenter);
            RectTransform plRt = actionProgressLabel.GetComponent<RectTransform>();
            plRt.offsetMin = new Vector2(8f, 16f);
            plRt.offsetMax = new Vector2(-8f, -4f);

            GameObject progTrack = CreatePanel("ProgTrack", actionProgressPanel.transform, new Vector2(0.5f, 0f), new Vector2(0f, 10f), new Vector2(348f, 10f), new Color(0.18f, 0.22f, 0.28f, 1f));
            progTrack.GetComponent<Image>().raycastTarget = false;
            GameObject progFillObj = new GameObject("ProgFill", typeof(RectTransform), typeof(Image));
            progFillObj.transform.SetParent(progTrack.transform, false);
            RectTransform pfRt = progFillObj.GetComponent<RectTransform>();
            pfRt.anchorMin = Vector2.zero;
            pfRt.anchorMax = new Vector2(0f, 1f);
            pfRt.offsetMin = Vector2.zero;
            pfRt.offsetMax = Vector2.zero;
            actionProgressFill = progFillObj.GetComponent<Image>();
            actionProgressFill.color = new Color(0.92f, 0.26f, 0.28f, 1f);
            actionProgressFill.raycastTarget = false;
            actionProgressPanel.SetActive(false);

            // 3. Nhãn tương tác ngay dưới tâm ngắm
            promptPanel = CreatePanel("PromptPanel", transform, new Vector2(0.5f, 0.5f), new Vector2(0f, -68f), new Vector2(680f, 42f), new Color(0.05f, 0.08f, 0.12f, 0.85f));
            promptPanel.GetComponent<Image>().raycastTarget = false;
            promptText = CreateText("PromptText", promptPanel.transform, string.Empty, 19, new Color(1f, 0.92f, 0.45f, 1f), TextAnchor.MiddleCenter);
            promptPanel.SetActive(false);

            // 4. Thông báo ở giữa phía trên
            notificationPanel = CreatePanel("NotificationPanel", transform, new Vector2(0.5f, 1f), new Vector2(0f, -64f), new Vector2(820f, 48f), new Color(0.06f, 0.09f, 0.14f, 0.90f));
            notificationPanel.GetComponent<Image>().raycastTarget = false;
            notificationText = CreateText("NotificationText", notificationPanel.transform, string.Empty, 19, Color.white, TextAnchor.MiddleCenter);
            notificationPanel.SetActive(false);

            // 5. Góc dưới trái: Thanh HP & Stamina (GDD Bảng 5.1)
            BuildHealthAndStaminaHUD();

            // 6. Giữa phía dưới: Thanh Hành Trang 9 ô [1-9] (GDD Bảng 5.1)
            BuildBottomHotbarHUD();

            // 7. Góc dưới phải: Ô Năng Lực DNA [X] + Thông tin Vũ khí + Pin Đèn pin
            BuildAbilityAndWeaponHUD();
            BuildBatteryHUD();

            // 8. Góc trên trái: Mục tiêu nhiệm vụ hiện tại (mặc định ẩn)
            objectivePanel = CreatePanel("ObjectiveHUDPanel", transform, new Vector2(0f, 1f), new Vector2(236f, -60f), new Vector2(440f, 92f), new Color(0.05f, 0.08f, 0.13f, 0.84f));
            objectivePanel.GetComponent<Image>().raycastTarget = false;
            objectiveText = CreateText("ObjectiveText", objectivePanel.transform, string.Empty, 16, new Color(0.92f, 0.96f, 1f, 1f), TextAnchor.MiddleLeft);
            objectiveText.lineSpacing = 1.25f;
            RectTransform objRt = objectiveText.GetComponent<RectTransform>();
            objRt.offsetMin = new Vector2(16f, 8f);
            objRt.offsetMax = new Vector2(-12f, -8f);
            objectivePanel.SetActive(false);

            // 9. Góc trên phải: Túi Đồ & Tài Liệu [Tab] + Nút Hướng Dẫn [F1]
            BuildTopRightActionBar();

            // 10. Popups trong game
            BuildClawSlashOverlay();
            BuildInventoryPopup();
            BuildDocumentViewerPopup();
            BuildConfirmDialogPopup();
            BuildHelpPopup();
            BuildPasscodePopup();
            BuildCctvOverlay();

            // Gom toàn bộ HUD và popup gameplay vào một root riêng để ẩn hoàn toàn ở Main Menu/Settings.
            GroupGameplayHudElements();

            // 11. Luồng màn hình chính: Main Menu, Pause, Settings, Game Over
            // Main MenuVideoCanvas và SettingsCanvas đều dùng giao diện đã thiết kế trong Scene.
            BuildPauseMenuScreen();
            // Không gọi BuildSettingsScreen(): tránh tạo một SettingsScreen thứ hai bằng code.
            settingsRoot = null;
            BuildGameOverScreen();
            BuildSaveSlotsPopup();

            // 12. Lớp Fade đen ngắn cho sự kiện cốt truyện SB5
            GameObject fadeObj = new GameObject("BlackFadeOverlay", typeof(RectTransform), typeof(Image));
            fadeObj.transform.SetParent(transform, false);
            RectTransform fadeRt = fadeObj.GetComponent<RectTransform>();
            fadeRt.anchorMin = Vector2.zero;
            fadeRt.anchorMax = Vector2.one;
            fadeRt.offsetMin = Vector2.zero;
            fadeRt.offsetMax = Vector2.zero;
            blackFadeImage = fadeObj.GetComponent<Image>();
            blackFadeImage.color = Color.black;
            blackFadeImage.raycastTarget = false;
            fadeObj.SetActive(false);
        }

        private void GroupGameplayHudElements()
        {
            if (gameplayHudRoot != null) return;

            gameplayHudRoot = new GameObject("GameplayHUD_Root", typeof(RectTransform));
            gameplayHudRoot.transform.SetParent(transform, false);
            RectTransform rootRect = gameplayHudRoot.GetComponent<RectTransform>();
            rootRect.anchorMin = Vector2.zero;
            rootRect.anchorMax = Vector2.one;
            rootRect.offsetMin = Vector2.zero;
            rootRect.offsetMax = Vector2.zero;

            // Tất cả UI con đã được tạo đến thời điểm này thuộc gameplay. EventSystem phải ở ngoài root.
            for (int i = transform.childCount - 1; i >= 0; i--)
            {
                Transform child = transform.GetChild(i);
                if (child == gameplayHudRoot.transform) continue;
                if (sceneSettingsCanvas != null && child.gameObject == sceneSettingsCanvas) continue;
                if (child.GetComponent<EventSystem>() != null) continue;
                child.SetParent(gameplayHudRoot.transform, false);
            }

            gameplayHudRoot.SetActive(false);
        }

        private void BuildHealthAndStaminaHUD()
        {
            GameObject hpRoot = CreatePanel("HealthStaminaHUD", transform, new Vector2(0f, 0f), new Vector2(158f, 52f), new Vector2(280f, 68f), new Color(0.05f, 0.08f, 0.12f, 0.84f));
            hpRoot.GetComponent<Image>().raycastTarget = false;

            GameObject hpTrack = CreatePanel("HPTrack", hpRoot.transform, new Vector2(0.5f, 1f), new Vector2(0f, -22f), new Vector2(252f, 24f), new Color(0.16f, 0.18f, 0.22f, 1f));
            hpTrack.GetComponent<Image>().raycastTarget = false;

            GameObject hpFillObj = new GameObject("HPFill", typeof(RectTransform), typeof(Image));
            hpFillObj.transform.SetParent(hpTrack.transform, false);
            RectTransform hfRt = hpFillObj.GetComponent<RectTransform>();
            hfRt.anchorMin = Vector2.zero;
            hfRt.anchorMax = Vector2.one;
            hfRt.offsetMin = Vector2.zero;
            hfRt.offsetMax = Vector2.zero;
            hpFillBar = hpFillObj.GetComponent<Image>();
            hpFillBar.color = new Color(0.22f, 0.78f, 0.42f, 1f);
            hpFillBar.raycastTarget = false;

            hpValueText = CreateText("HPText", hpTrack.transform, "HP  100 / 100", 15, Color.white, TextAnchor.MiddleCenter);

            // Thanh Stamina mảnh ngay bên dưới HP
            GameObject stTrack = CreatePanel("StaminaTrack", hpRoot.transform, new Vector2(0.5f, 0f), new Vector2(0f, 14f), new Vector2(252f, 10f), new Color(0.14f, 0.16f, 0.20f, 1f));
            stTrack.GetComponent<Image>().raycastTarget = false;

            GameObject stFillObj = new GameObject("StaminaFill", typeof(RectTransform), typeof(Image));
            stFillObj.transform.SetParent(stTrack.transform, false);
            RectTransform sfRt = stFillObj.GetComponent<RectTransform>();
            sfRt.anchorMin = Vector2.zero;
            sfRt.anchorMax = Vector2.one;
            sfRt.offsetMin = Vector2.zero;
            sfRt.offsetMax = Vector2.zero;
            staminaFillBar = stFillObj.GetComponent<Image>();
            staminaFillBar.color = new Color(0.28f, 0.76f, 0.96f, 1f);
            staminaFillBar.raycastTarget = false;
        }

        private void BuildBottomHotbarHUD()
        {
            // Không tạo Hotbar mới bằng code nữa. Chỉ dùng 9 ô được thiết kế trong Scene.
            HideLegacyCodeHotbar();

            if (TryBindSceneHotbar())
            {
                usingSceneHotbar = true;
                Debug.Log("[GameHUDManager] SUCCESS: Đã bind đủ 9 slot Hotbar trong Scene.", this);
                return;
            }

            usingSceneHotbar = false;
            Debug.LogError(
                "[GameHUDManager] Không tìm thấy đủ Slot_01..Slot_09 trong Scene. " +
                "Hotbar code cũ đã bị vô hiệu hóa để tránh hiển thị thanh trùng. " +
                "Kiểm tra tên các slot trong Hierarchy.",
                this);
        }

        private void HideLegacyCodeHotbar()
        {
            // Tìm cả object active/inactive trong Scene, không đụng tới HotbarRoot mới.
            Transform[] allTransforms = Resources.FindObjectsOfTypeAll<Transform>();
            int hiddenCount = 0;
            for (int i = 0; i < allTransforms.Length; i++)
            {
                Transform candidate = allTransforms[i];
                if (candidate == null || !candidate.gameObject.scene.IsValid())
                    continue;

                if (candidate.name.Equals("BottomHotbar9", StringComparison.OrdinalIgnoreCase))
                {
                    candidate.gameObject.SetActive(false);
                    hiddenCount++;
                }
            }

            if (hiddenCount > 0)
                Debug.Log($"[GameHUDManager] Đã ẩn {hiddenCount} BottomHotbar9 cũ.", this);
        }

        private Transform FindSceneTransformByName(string targetName)
        {
            if (string.IsNullOrWhiteSpace(targetName)) return null;

            Transform[] allTransforms = Resources.FindObjectsOfTypeAll<Transform>();
            for (int i = 0; i < allTransforms.Length; i++)
            {
                Transform candidate = allTransforms[i];
                if (candidate == null || !candidate.gameObject.scene.IsValid())
                    continue;

                if (candidate.name.Equals(targetName, StringComparison.OrdinalIgnoreCase))
                    return candidate;
            }

            return null;
        }

        private bool TryBindSceneHotbar()
        {
            // Tìm từng slot trực tiếp trong Scene để không phụ thuộc HotbarRoot/HotbarFrame
            // có bị lồng thêm một cấp hoặc đổi vị trí trong Hierarchy hay không.
            Transform[] slots = new Transform[9];

            for (int i = 0; i < slots.Length; i++)
            {
                slots[i] = FindSceneTransformByName($"Slot_{i + 1:00}");
                if (slots[i] == null)
                {
                    Debug.LogError(
                        $"[GameHUDManager] Không tìm thấy GameObject Slot_{i + 1:00} trong Scene.",
                        this);
                    return false;
                }
            }

            // Đảm bảo các slot đều thuộc cùng một HotbarFrame để tránh bind nhầm UI khác.
            Transform commonParent = slots[0].parent;
            if (commonParent == null)
            {
                Debug.LogError("[GameHUDManager] Slot_01 không có parent hợp lệ.", this);
                return false;
            }

            for (int i = 1; i < slots.Length; i++)
            {
                if (slots[i].parent != commonParent)
                {
                    Debug.LogError(
                        "[GameHUDManager] 9 slot tìm thấy không cùng parent. " +
                        "Không thể bind Hotbar an toàn.",
                        this);
                    return false;
                }
            }

            for (int i = 0; i < slots.Length; i++)
            {
                Transform slot = slots[i];
                Transform bgTransform = FindChildRecursive(slot, "SlotBackground");
                Transform iconTransform = FindChildRecursive(slot, "ItemIcon");
                Transform countTransform = FindChildRecursive(slot, "CountText");

                hotbarSlotBgs[i] = bgTransform != null
                    ? bgTransform.GetComponent<Image>()
                    : slot.GetComponent<Image>();

                hotbarSlotIcons[i] = iconTransform != null
                    ? iconTransform.GetComponent<Image>()
                    : null;

                hotbarSlotTexts[i] = FindTextComponent(countTransform);

                if (hotbarSlotBgs[i] == null)
                {
                    Debug.LogError($"[GameHUDManager] Slot_{i + 1:00} thiếu Image SlotBackground.", slot);
                    return false;
                }

                RectTransform bgRect = hotbarSlotBgs[i].rectTransform;
                hotbarBgOriginalOffsetMin[i] = bgRect.offsetMin;
                hotbarBgOriginalOffsetMax[i] = bgRect.offsetMax;
                hotbarBgOriginalSizeDelta[i] = bgRect.sizeDelta;

                if (hotbarSlotTexts[i] == null)
                {
                    Debug.LogError($"[GameHUDManager] Slot_{i + 1:00} thiếu Text/TMP trong CountText.", slot);
                    return false;
                }

                Button button = slot.GetComponent<Button>();
                if (button == null) button = slot.gameObject.AddComponent<Button>();
                if (button.targetGraphic == null)
                    button.targetGraphic = hotbarSlotBgs[i];

                int slotIndex = i;
                button.onClick.AddListener(() => HandleInventorySlotClicked(slotIndex));

                hotbarSlotBgs[i].raycastTarget = true;

                if (hotbarSlotIcons[i] != null)
                {
                    hotbarSlotIcons[i].raycastTarget = false;
                    hotbarSlotIcons[i].gameObject.SetActive(false);
                }

                SetComponentText(hotbarSlotTexts[i], string.Empty);
                Graphic textGraphic = hotbarSlotTexts[i] as Graphic;
                if (textGraphic != null) textGraphic.raycastTarget = false;

                hotbarSlotItemIds[i] = string.Empty;
            }

            return true;
        }

        private void ApplyHotbarSlotBackgroundSize(int slotIndex, bool selected)
        {
            if (slotIndex < 0 || slotIndex >= hotbarSlotBgs.Length ||
                hotbarSlotBgs[slotIndex] == null)
                return;

            RectTransform rect = hotbarSlotBgs[slotIndex].rectTransform;
            if (selected)
            {
                // Mở rộng khung White ra ngoài 5px mỗi cạnh.
                // Khi nền gốc có Left/Right/Top/Bottom = 0,
                // trạng thái được chọn sẽ thành -5 ở cả bốn cạnh.
                rect.offsetMin = hotbarBgOriginalOffsetMin[slotIndex] -
                    new Vector2(5f, 5f);
                rect.offsetMax = hotbarBgOriginalOffsetMax[slotIndex] +
                    new Vector2(5f, 5f);
            }
            else
            {
                rect.offsetMin = hotbarBgOriginalOffsetMin[slotIndex];
                rect.offsetMax = hotbarBgOriginalOffsetMax[slotIndex];
            }
        }

        private Component FindTextComponent(Transform root)
        {
            if (root == null) return null;

            Component[] components = root.GetComponentsInChildren<Component>(true);
            for (int i = 0; i < components.Length; i++)
            {
                Component component = components[i];
                if (component == null) continue;

                string typeName = component.GetType().Name;
                if (typeName == "TextMeshProUGUI" ||
                    typeName == "TMP_Text" ||
                    component is Text)
                    return component;
            }

            return null;
        }

        private Sprite GetHotbarIcon(ItemCategory category)
        {
            if (hotbarIconMappings == null) return null;

            for (int i = 0; i < hotbarIconMappings.Length; i++)
            {
                HotbarIconMapping mapping = hotbarIconMappings[i];
                if (mapping != null && mapping.category == category && mapping.sprite != null)
                    return mapping.sprite;
            }

            return null;
        }

        private void SetHotbarText(int slotIndex, string value)
        {
            if (slotIndex < 0 || slotIndex >= hotbarSlotTexts.Length) return;
            SetComponentText(hotbarSlotTexts[slotIndex], value);
        }

        private void SetComponentText(Component component, string value)
        {
            if (component == null) return;

            Text legacyText = component as Text;
            if (legacyText != null)
            {
                legacyText.text = value;
                return;
            }

            PropertyInfo textProperty = component.GetType().GetProperty(
                "text", BindingFlags.Instance | BindingFlags.Public);

            if (textProperty != null && textProperty.CanWrite &&
                textProperty.PropertyType == typeof(string))
            {
                textProperty.SetValue(component, value, null);
            }
        }

        private void BuildAbilityAndWeaponHUD()
        {
            // Ô năng lực DNA góc dưới phải (GDD Bảng 5.1)
            abilityPanel = CreatePanel("DNAAbilityHUD", transform, new Vector2(1f, 0f), new Vector2(-180f, 48f), new Vector2(320f, 64f), new Color(0.06f, 0.08f, 0.12f, 0.84f));
            abilityBgImage = abilityPanel.GetComponent<Image>();
            abilityBgImage.raycastTarget = false;

            abilityTitleText = CreateText("AbilityTitle", abilityPanel.transform, "NĂNG LỰC DNA [X]", 15, new Color(0.88f, 0.96f, 1f, 1f), TextAnchor.UpperCenter);
            RectTransform atRt = abilityTitleText.GetComponent<RectTransform>();
            atRt.offsetMin = new Vector2(8f, 28f);
            atRt.offsetMax = new Vector2(-8f, -6f);

            abilityStatusText = CreateText("AbilityStatus", abilityPanel.transform, "Trống (Giữ Chuột Trái 2s trên xác quái)", 13, new Color(0.60f, 0.66f, 0.74f, 1f), TextAnchor.LowerCenter);
            RectTransform asRt = abilityStatusText.GetComponent<RectTransform>();
            asRt.offsetMin = new Vector2(8f, 6f);
            asRt.offsetMax = new Vector2(-8f, -26f);

            // Thanh trạng thái Vũ khí nằm ngay trên Ô năng lực
            weaponPanel = CreatePanel("WeaponHUDPanel", transform, new Vector2(1f, 0f), new Vector2(-260f, 114f), new Vector2(480f, 42f), new Color(0.05f, 0.07f, 0.1f, 0.86f));
            weaponPanel.GetComponent<Image>().raycastTarget = false;
            weaponText = CreateText("WeaponText", weaponPanel.transform, string.Empty, 16, Color.white, TextAnchor.MiddleCenter);
            weaponPanel.SetActive(false);
        }

        private void UpdateBatteryHUD()
        {
            if (batteryPanel == null || boundBattery == null || boundFlashlight == null) return;

            float percentage = boundBattery.BatteryPercentage;
            bool shouldShow = boundFlashlight.HasFlashlight && (boundFlashlight.IsFlashlightOn || percentage < 0.25f);

            if (batteryPanel.activeSelf != shouldShow) batteryPanel.SetActive(shouldShow);
            if (!shouldShow) return;

            int activeBars = Mathf.Clamp(Mathf.CeilToInt(percentage * 4f), 0, 4);
            if (activeBars != lastBatteryBarCount)
            {
                lastBatteryBarCount = activeBars;
                Color activeColor = activeBars == 1 ? new Color(1f, 0.8f, 0.4f, 1f) : new Color(0.82f, 0.96f, 1f, 1f);
                Color emptyColor = new Color(0.22f, 0.26f, 0.31f, 1f);

                for (int i = 0; i < 4; i++)
                {
                    batteryBars[i].color = i < activeBars ? activeColor : emptyColor;
                }
            }

            int reserveCount = boundBattery.ReserveBatteryCount;
            if (reserveCount != lastReserveBatteryCount)
            {
                lastReserveBatteryCount = reserveCount;
                batteryReserveText.text = "x" + reserveCount;
            }
        }

        private void BuildBatteryHUD()
        {
            batteryPanel = CreatePanel("BatteryHUDPanel", transform, new Vector2(1f, 0f), new Vector2(-170f, 166f), new Vector2(300f, 44f), new Color(0.05f, 0.07f, 0.1f, 0.85f));
            batteryPanel.GetComponent<Image>().raycastTarget = false;

            GameObject labelPanel = CreatePanel("BatteryLabelPanel", batteryPanel.transform, new Vector2(0f, 0.5f), new Vector2(38f, 0f), new Vector2(60f, 40f), Color.clear);
            labelPanel.GetComponent<Image>().raycastTarget = false;
            CreateText("BatteryLabel", labelPanel.transform, "PIN", 18, Color.white, TextAnchor.MiddleCenter);

            for (int i = 0; i < 4; i++)
            {
                GameObject bar = CreatePanel("BatteryBar_" + i, batteryPanel.transform, new Vector2(0f, 0.5f), new Vector2(88f + i * 32f, 0f), new Vector2(26f, 20f), new Color(0.82f, 0.96f, 1f, 1f));
                batteryBars[i] = bar.GetComponent<Image>();
                batteryBars[i].raycastTarget = false;
            }

            GameObject reservePanel = CreatePanel("BatteryReservePanel", batteryPanel.transform, new Vector2(1f, 0.5f), new Vector2(-40f, 0f), new Vector2(64f, 40f), Color.clear);
            reservePanel.GetComponent<Image>().raycastTarget = false;
            batteryReserveText = CreateText("BatteryReserveText", reservePanel.transform, "x0", 18, Color.white, TextAnchor.MiddleCenter);
            batteryPanel.SetActive(false);
        }

        private void BuildTopRightActionBar()
        {
            bagIconTexture = GenerateBackpackIconTexture();

            GameObject bagBtnObj = CreatePanel("Btn_InventoryHUD", transform, new Vector2(1f, 1f), new Vector2(-114f, -44f), new Vector2(194f, 54f), new Color(0.08f, 0.12f, 0.18f, 0.92f));
            Button bagBtn = bagBtnObj.AddComponent<Button>();
            bagBtn.onClick.AddListener(ToggleInventoryPopup);

            GameObject iconObj = new GameObject("BagIcon");
            iconObj.transform.SetParent(bagBtnObj.transform, false);
            RectTransform iconRt = iconObj.AddComponent<RectTransform>();
            iconRt.anchorMin = new Vector2(0f, 0.5f);
            iconRt.anchorMax = new Vector2(0f, 0.5f);
            iconRt.anchoredPosition = new Vector2(26f, 0f);
            iconRt.sizeDelta = new Vector2(32f, 32f);
            RawImage iconImg = iconObj.AddComponent<RawImage>();
            iconImg.texture = bagIconTexture;
            iconImg.raycastTarget = false;

            GameObject bagLabelObj = new GameObject("BagLabel");
            bagLabelObj.transform.SetParent(bagBtnObj.transform, false);
            RectTransform blRt = bagLabelObj.AddComponent<RectTransform>();
            blRt.anchorMin = Vector2.zero;
            blRt.anchorMax = Vector2.one;
            blRt.offsetMin = new Vector2(46f, 0f);
            blRt.offsetMax = new Vector2(-34f, 0f);
            Text bagLabel = bagLabelObj.AddComponent<Text>();
            bagLabel.font = defaultFont;
            bagLabel.text = "TÚI / TÀI LIỆU\n[Tab]";
            bagLabel.fontSize = 14;
            bagLabel.fontStyle = FontStyle.Bold;
            bagLabel.color = new Color(0.9f, 0.96f, 1f, 1f);
            bagLabel.alignment = TextAnchor.MiddleLeft;
            bagLabel.raycastTarget = false;

            GameObject badgeObj = CreatePanel("BagCountBadge", bagBtnObj.transform, new Vector2(1f, 0.5f), new Vector2(-18f, 0f), new Vector2(28f, 28f), new Color(0.16f, 0.62f, 0.45f, 1f));
            bagBadgeText = CreateText("BadgeText", badgeObj.transform, "0", 15, Color.white, TextAnchor.MiddleCenter);


        }

        private void BuildInventoryPopup()
        {
            inventoryPopupRoot = CreatePanel("InventoryPopup", transform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(680f, 600f), new Color(0.05f, 0.08f, 0.12f, 0.96f));
            AddPanelOutline(inventoryPopupRoot, new Color(0.18f, 0.48f, 0.58f, 0.8f), 2f);

            GameObject titleBar = CreatePanel("TitleBar", inventoryPopupRoot.transform, new Vector2(0.5f, 1f), new Vector2(0f, -32f), new Vector2(640f, 42f), new Color(0.1f, 0.16f, 0.24f, 1f));
            CreateText("Title", titleBar.transform, "HÀNH TRANG (9 Ô) & TÀI LIỆU THU THẬP", 19, new Color(0.85f, 0.97f, 1f, 1f), TextAnchor.MiddleCenter);

            // 2 nút chuyển Tab: HÀNH TRANG | TÀI LIỆU
            GameObject tabItemsBtn = CreatePanel("TabItemsBtn", inventoryPopupRoot.transform, new Vector2(0.5f, 1f), new Vector2(-155f, -84f), new Vector2(300f, 38f), new Color(0.16f, 0.48f, 0.56f, 1f));
            tabItemsBtnBg = tabItemsBtn.GetComponent<Image>();
            tabItemsBtn.AddComponent<Button>().onClick.AddListener(() => SwitchInventoryTab(false));
            CreateText("TabItemsLbl", tabItemsBtn.transform, "HÀNH TRANG (9 Ô)", 16, Color.white, TextAnchor.MiddleCenter);

            GameObject tabDocsBtn = CreatePanel("TabDocsBtn", inventoryPopupRoot.transform, new Vector2(0.5f, 1f), new Vector2(155f, -84f), new Vector2(300f, 38f), new Color(0.12f, 0.16f, 0.22f, 1f));
            tabDocsBtnBg = tabDocsBtn.GetComponent<Image>();
            tabDocsBtn.AddComponent<Button>().onClick.AddListener(() => SwitchInventoryTab(true));
            CreateText("TabDocsLbl", tabDocsBtn.transform, "TÀI LIỆU / HỒ SƠ", 16, Color.white, TextAnchor.MiddleCenter);

            // Container Tab 1: Vật phẩm
            itemsTabContainer = CreatePanel("ItemsTabContainer", inventoryPopupRoot.transform, new Vector2(0.5f, 0.5f), new Vector2(0f, -18f), new Vector2(620f, 415f), Color.clear);
            itemsTabContainer.GetComponent<Image>().raycastTarget = false;

            GameObject emptyObj = CreatePanel("EmptyNotice", itemsTabContainer.transform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(560f, 90f), Color.clear);
            inventoryEmptyText = CreateText("EmptyText", emptyObj.transform, "Hành trang đang trống!\nNhìn vào vật phẩm bấm [E] để nhặt (hoặc [T] để cất vật đang cầm).", 19, new Color(0.7f, 0.78f, 0.85f, 1f), TextAnchor.MiddleCenter);

            const int maxSlots = 9;
            for (int i = 0; i < maxSlots; i++)
            {
                int slotIdx = i;
                float yPos = 178f - i * 44f;
                GameObject slotObj = CreatePanel($"InvSlot_{i}", itemsTabContainer.transform, new Vector2(0.5f, 0.5f), new Vector2(0f, yPos), new Vector2(600f, 38f), new Color(0.13f, 0.19f, 0.27f, 1f));
                slotObj.AddComponent<Button>().onClick.AddListener(() => HandleInventorySlotClicked(slotIdx));

                Text lbl = CreateText("SlotLabel", slotObj.transform, string.Empty, 17, Color.white, TextAnchor.MiddleLeft);
                RectTransform rt = lbl.GetComponent<RectTransform>();
                rt.offsetMin = new Vector2(16f, 0f);
                rt.offsetMax = new Vector2(-12f, 0f);

                slotObj.SetActive(false);
                inventorySlotObjects.Add(slotObj);
                inventorySlotLabels.Add(lbl);
                inventorySlotItemIds.Add(string.Empty);
            }

            // Container Tab 2: Tài liệu (không chiếm 9 ô chính)
            docsTabContainer = CreatePanel("DocsTabContainer", inventoryPopupRoot.transform, new Vector2(0.5f, 0.5f), new Vector2(0f, -18f), new Vector2(620f, 415f), Color.clear);
            docsTabContainer.GetComponent<Image>().raycastTarget = false;

            GameObject docsEmptyObj = CreatePanel("DocsEmpty", docsTabContainer.transform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(560f, 90f), Color.clear);
            docsEmptyText = CreateText("DocsEmptyTxt", docsEmptyObj.transform, "Chưa thu thập tài liệu nào.\nHãy đọc sổ ghi chép, hồ sơ hoặc dữ liệu USB trong trụ sở.", 19, new Color(0.7f, 0.78f, 0.85f, 1f), TextAnchor.MiddleCenter);

            const int maxDocs = 8;
            for (int i = 0; i < maxDocs; i++)
            {
                int docIdx = i;
                float yPos = 170f - i * 46f;
                GameObject dObj = CreatePanel($"DocSlot_{i}", docsTabContainer.transform, new Vector2(0.5f, 0.5f), new Vector2(0f, yPos), new Vector2(600f, 40f), new Color(0.15f, 0.18f, 0.24f, 1f));
                dObj.AddComponent<Button>().onClick.AddListener(() => HandleDocumentSlotClicked(docIdx));

                Text dLbl = CreateText("DocLabel", dObj.transform, string.Empty, 17, new Color(1f, 0.94f, 0.78f, 1f), TextAnchor.MiddleLeft);
                RectTransform rt = dLbl.GetComponent<RectTransform>();
                rt.offsetMin = new Vector2(16f, 0f);
                rt.offsetMax = new Vector2(-12f, 0f);

                dObj.SetActive(false);
                docSlotObjects.Add(dObj);
                docSlotLabels.Add(dLbl);
            }
            docsTabContainer.SetActive(false);

            CreateButton(inventoryPopupRoot.transform, "ĐÓNG [Tab / Esc]", new Vector2(0f, -264f), new Vector2(260f, 42f), CloseAllOverlayPopups, new Color(0.45f, 0.16f, 0.16f, 1f));
            inventoryPopupRoot.SetActive(false);
        }

        private void BuildDocumentViewerPopup()
        {
            documentViewerRoot = CreatePanel("DocumentViewerPopup", transform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(740f, 560f), new Color(0.06f, 0.08f, 0.11f, 0.98f));
            AddPanelOutline(documentViewerRoot, new Color(0.22f, 0.50f, 0.58f, 0.8f), 2f);

            GameObject titleBar = CreatePanel("DocTitleBar", documentViewerRoot.transform, new Vector2(0.5f, 1f), new Vector2(0f, -34f), new Vector2(700f, 44f), new Color(0.14f, 0.20f, 0.28f, 1f));
            docViewerTitleText = CreateText("DocTitle", titleBar.transform, "TÀI LIỆU", 19, new Color(1f, 0.92f, 0.62f, 1f), TextAnchor.MiddleCenter);

            GameObject bodyBox = CreatePanel("DocBodyBox", documentViewerRoot.transform, new Vector2(0.5f, 0.5f), new Vector2(0f, 4f), new Vector2(680f, 390f), new Color(0.09f, 0.11f, 0.15f, 0.95f));
            docViewerBodyText = CreateText("DocBodyText", bodyBox.transform, string.Empty, 18, new Color(0.92f, 0.95f, 0.98f, 1f), TextAnchor.UpperLeft);
            docViewerBodyText.fontStyle = FontStyle.Normal;
            docViewerBodyText.horizontalOverflow = HorizontalWrapMode.Wrap;
            docViewerBodyText.verticalOverflow = VerticalWrapMode.Overflow;
            docViewerBodyText.lineSpacing = 1.35f;
            RectTransform rt = docViewerBodyText.GetComponent<RectTransform>();
            rt.offsetMin = new Vector2(24f, 18f);
            rt.offsetMax = new Vector2(-24f, -18f);

            CreateButton(documentViewerRoot.transform, "ĐÓNG TÀI LIỆU [Esc]", new Vector2(0f, -242f), new Vector2(280f, 44f), CloseAllOverlayPopups, new Color(0.16f, 0.44f, 0.34f, 1f));
            documentViewerRoot.SetActive(false);
        }

        private void BuildConfirmDialogPopup()
        {
            confirmDialogRoot = CreatePanel("ConfirmDialogPopup", transform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(540f, 260f), new Color(0.06f, 0.08f, 0.12f, 0.98f));

            GameObject titleBar = CreatePanel("ConfirmTitleBar", confirmDialogRoot.transform, new Vector2(0.5f, 1f), new Vector2(0f, -30f), new Vector2(500f, 40f), new Color(0.32f, 0.12f, 0.14f, 1f));
            confirmTitleText = CreateText("ConfirmTitle", titleBar.transform, "XÁC NHẬN", 18, Color.white, TextAnchor.MiddleCenter);

            GameObject bodyBox = CreatePanel("ConfirmBodyBox", confirmDialogRoot.transform, new Vector2(0.5f, 0.5f), new Vector2(0f, 10f), new Vector2(490f, 110f), Color.clear);
            confirmBodyText = CreateText("ConfirmBody", bodyBox.transform, string.Empty, 18, new Color(0.94f, 0.96f, 1f, 1f), TextAnchor.MiddleCenter);

            CreateButton(confirmDialogRoot.transform, "ĐỒNG Ý GHI ĐÈ", new Vector2(-115f, -86f), new Vector2(200f, 44f), () =>
            {
                Action cb = onConfirmYes;
                onConfirmYes = null;
                onConfirmNo = null;
                CloseAllOverlayPopups();
                cb?.Invoke();
            }, new Color(0.16f, 0.50f, 0.30f, 1f));

            CreateButton(confirmDialogRoot.transform, "HỦY BỎ", new Vector2(115f, -86f), new Vector2(200f, 44f), () =>
            {
                Action cb = onConfirmNo;
                onConfirmYes = null;
                onConfirmNo = null;
                CloseAllOverlayPopups();
                cb?.Invoke();
            }, new Color(0.48f, 0.18f, 0.18f, 1f));

            confirmDialogRoot.SetActive(false);
        }

        private void BuildHelpPopup()
        {
            helpPopupRoot = CreatePanel("HelpGuidePopup", transform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(820f, 650f), new Color(0.05f, 0.08f, 0.12f, 0.97f));
            AddPanelOutline(helpPopupRoot, new Color(0.22f, 0.50f, 0.58f, 0.8f), 2f);

            GameObject titleBar = CreatePanel("TitleBar", helpPopupRoot.transform, new Vector2(0.5f, 1f), new Vector2(0f, -32f), new Vector2(780f, 44f), new Color(0.14f, 0.18f, 0.24f, 1f));
            CreateText("Title", titleBar.transform, "HƯỚNG DẪN ĐIỀU KHIỂN CHUẨN GDD — EVO-DNA", 21, new Color(1f, 0.92f, 0.5f, 1f), TextAnchor.MiddleCenter);

            string guideBody =
                "-  [W A S D]                      :  Di chuyển nhân vật\n" +
                "-  [Giữ Shift]                    :  Chạy nhanh (tốn thể lực, phát tiếng ồn 14m)\n" +
                "-  [Giữ Ctrl hoặc C]          :  Cúi người / đi lén giảm tiếng động\n" +
                "-  [Space]                         :  Nhảy (không nhảy khi đang cúi hoặc kéo đồ)\n" +
                "-  [E]                                :  Tương tác: Mở/Đóng cửa | Nhặt đồ | Đọc tài liệu | Ẩn nấp\n" +
                "-  [Giữ Chuột Trái]           :  Kéo/đẩy đồ vật chắn cửa | Giữ 2s trên xác quái để Hấp thụ DNA\n" +
                "-  [F] / [Cuộn chuột]         :  Rút/Cất Súng [F]  |  Đổi vũ khí Dao <-> Súng [Cuộn chuột]\n" +
                "-  [Chuột Trái / Phải / R]   :  Tấn công [Trái]  |  Ngắm súng [Phải]  |  Nạp đạn [R]\n" +
                "-  [Q]  /  [V]                      :  Bật/Tắt Đèn pin [Q]  |  Chế độ Đèn UV [V]\n" +
                "-  [X]                                :  Kích hoạt Năng lực DNA (Lướt nhanh / Tàng hình)\n" +
                "-  [H]                                :  Hồi máu nhanh (tự ưu tiên Băng gạc +25 / Bộ sơ cứu +50)\n" +
                "-  [G] / [T]                        :  Ném vật thể / Bình hóa chất [G]  |  Cất vật đang cầm vào túi [T]\n" +
                "-  [1 – 9] / [Tab]                :  Chọn nhanh 9 ô Hành trang [1-9]  |  Mở Túi đồ & Tài liệu [Tab]\n" +
                "-  [Esc] / [F1]                    :  Tạm dừng game [Esc]  |  Mở / Đóng bảng Hướng Dẫn [F1]";

            GameObject bodyBox = CreatePanel("GuideBody", helpPopupRoot.transform, new Vector2(0.5f, 0.5f), new Vector2(0f, 8f), new Vector2(760f, 490f), new Color(0.08f, 0.11f, 0.16f, 0.92f));
            Text bodyTxt = CreateText("BodyText", bodyBox.transform, guideBody, 17, new Color(0.92f, 0.96f, 1f, 1f), TextAnchor.MiddleLeft);
            bodyTxt.lineSpacing = 1.32f;
            RectTransform bRt = bodyTxt.GetComponent<RectTransform>();
            bRt.offsetMin = new Vector2(22f, 10f);
            bRt.offsetMax = new Vector2(-22f, -10f);

            CreateButton(helpPopupRoot.transform, "ĐÃ HIỂU — ĐÓNG [F1 / Esc]", new Vector2(0f, -284f), new Vector2(320f, 44f), CloseAllOverlayPopups, new Color(0.15f, 0.45f, 0.28f, 1f));
            helpPopupRoot.SetActive(false);
        }

        private void BuildPauseMenuScreen()
        {
            pauseMenuRoot = CreateFullScreenOverlay("PauseMenuScreen", Color.clear);

            // Root trong suốt; các lớp hình ảnh bên dưới không chặn thao tác chuột.
            Image pauseRootImage = pauseMenuRoot.GetComponent<Image>();
            if (pauseRootImage != null)
            {
                pauseRootImage.color = Color.clear;
                pauseRootImage.raycastTarget = true;
            }
            pauseMenuRoot.transform.SetAsLastSibling();

            // Lớp nền dùng đúng sprite Rectangle 9 của Main Menu/Figma.
            GameObject baseOverlay = new GameObject("Overlay_Rectangle9", typeof(RectTransform), typeof(Image));
            baseOverlay.transform.SetParent(pauseMenuRoot.transform, false);
            RectTransform baseRt = baseOverlay.GetComponent<RectTransform>();
            baseRt.anchorMin = Vector2.zero;
            baseRt.anchorMax = Vector2.one;
            baseRt.offsetMin = Vector2.zero;
            baseRt.offsetMax = Vector2.zero;
            Image baseImage = baseOverlay.GetComponent<Image>();
            baseImage.sprite = LoadPauseSprite("background effect");
            baseImage.color = Color.white;
            baseImage.type = Image.Type.Simple;
            baseImage.preserveAspect = false;
            baseImage.raycastTarget = false;

            // Dải chuyển sắc ngang Rectangle 38.
            GameObject gradientBand = new GameObject("Overlay_Rectangle38", typeof(RectTransform), typeof(Image));
            gradientBand.transform.SetParent(pauseMenuRoot.transform, false);
            RectTransform bandRt = gradientBand.GetComponent<RectTransform>();
            bandRt.anchorMin = new Vector2(0f, 0.2f);
            bandRt.anchorMax = new Vector2(1f, 0.65f);
            bandRt.offsetMin = Vector2.zero;
            bandRt.offsetMax = Vector2.zero;
            Image gradientImage = gradientBand.GetComponent<Image>();
            gradientImage.sprite = LoadPauseSprite("Rectangle 38");
            gradientImage.color = Color.white;
            gradientImage.type = Image.Type.Simple;
            gradientImage.preserveAspect = false;
            gradientImage.raycastTarget = false;

            // Tiêu đề đặt cùng vị trí và kích thước với logo Main Menu.
            Sprite pauseTitleSprite = LoadPauseSprite("TẠM DỪNG");
            if (pauseTitleSprite == null)
                pauseTitleSprite = LoadPauseSprite("TAM DUNG");

            if (pauseTitleSprite != null)
            {
                GameObject titleObject = new GameObject("PauseTitleImage", typeof(RectTransform), typeof(Image));
                titleObject.transform.SetParent(pauseMenuRoot.transform, false);
                RectTransform titleRt = titleObject.GetComponent<RectTransform>();
                titleRt.anchorMin = new Vector2(0f, 1f);
                titleRt.anchorMax = new Vector2(0f, 1f);
                titleRt.pivot = new Vector2(0f, 1f);
                titleRt.anchoredPosition = new Vector2(100f, -60f);
                titleRt.sizeDelta = new Vector2(850f, 267f);
                Image titleImage = titleObject.GetComponent<Image>();
                titleImage.sprite = pauseTitleSprite;
                titleImage.color = Color.white;
                titleImage.preserveAspect = true;
                titleImage.raycastTarget = false;
            }
            else
            {
                Debug.LogWarning("[GameHUDManager] Không tìm thấy Sprite 'TẠM DỪNG' trong Assets/evo-dna/UI/Sprites. Tạm dùng Text.");
                GameObject titleObject = new GameObject("PauseTitleFallback", typeof(RectTransform), typeof(Text));
                titleObject.transform.SetParent(pauseMenuRoot.transform, false);
                RectTransform titleRt = titleObject.GetComponent<RectTransform>();
                titleRt.anchorMin = new Vector2(0f, 1f);
                titleRt.anchorMax = new Vector2(0f, 1f);
                titleRt.pivot = new Vector2(0f, 1f);
                titleRt.anchoredPosition = new Vector2(53f, -156f);
                titleRt.sizeDelta = new Vector2(850f, 242f);
                Text title = titleObject.GetComponent<Text>();
                title.font = LoadPauseFont();
                title.text = "TẠM DỪNG";
                title.fontSize = 84;
                title.fontStyle = FontStyle.Bold;
                title.color = new Color(0.96f, 0.16f, 0.19f, 1f);
                title.alignment = TextAnchor.MiddleLeft;
                title.raycastTarget = false;
            }

            // Container khớp vị trí Main Menu (X=142, Y=-577).
            // Pause có 4 lựa chọn sau khi chuyển Hướng dẫn vào Cài đặt.
            GameObject menuContainer = new GameObject("PauseMenuContainer", typeof(RectTransform), typeof(VerticalLayoutGroup));
            menuContainer.transform.SetParent(pauseMenuRoot.transform, false);
            RectTransform menuRt = menuContainer.GetComponent<RectTransform>();
            menuRt.anchorMin = new Vector2(0f, 1f);
            menuRt.anchorMax = new Vector2(0f, 1f);
            menuRt.pivot = new Vector2(0f, 1f);
            menuRt.anchoredPosition = new Vector2(142f, -425f);
            menuRt.sizeDelta = new Vector2(500f, 325f);

            VerticalLayoutGroup layout = menuContainer.GetComponent<VerticalLayoutGroup>();
            layout.padding = new RectOffset(0, 0, 0, 0);
            layout.spacing = 15f;
            layout.childAlignment = TextAnchor.UpperLeft;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = false;
            layout.childForceExpandHeight = false;

            firstPauseMenuButton = CreatePauseMenuItem(
                menuContainer.transform, "Tiếp tục (ESC)", new Vector2(500f, 70f),
                () => GameFlowManager.Instance.ResumeGame(), true);

            CreatePauseMenuItem(
                menuContainer.transform, "Game mới", new Vector2(500f, 70f), OpenNewGameConfirmPopup);

            CreatePauseMenuItem(
                menuContainer.transform, "Cài đặt", new Vector2(500f, 70f),
                () => GameFlowManager.Instance.OpenSettings());

            CreatePauseMenuItem(
                menuContainer.transform, "Thoát", new Vector2(500f, 70f), OpenExitConfirmPopup);

            BuildNewGameConfirmPopup();
            BuildExitConfirmPopup();
            pauseMenuRoot.SetActive(false);
        }

        private Texture2D CreatePauseGradientTexture()
        {
            if (pauseGradientTexture != null) return pauseGradientTexture;

            const int width = 256;
            pauseGradientTexture = new Texture2D(width, 1, TextureFormat.RGBA32, false);
            pauseGradientTexture.name = "PauseMenuHorizontalGradient";
            pauseGradientTexture.wrapMode = TextureWrapMode.Clamp;
            pauseGradientTexture.filterMode = FilterMode.Bilinear;

            Color left = new Color(0.005f, 0.008f, 0.01f, 0.94f);
            Color right = new Color(0.78f, 0.79f, 0.80f, 0.58f);
            for (int x = 0; x < width; x++)
            {
                float t = x / (float)(width - 1);
                // Chuyển sắc mượt, hơi giữ vùng tối lâu hơn ở nửa trái.
                t = Mathf.SmoothStep(0f, 1f, t);
                pauseGradientTexture.SetPixel(x, 0, Color.Lerp(left, right, t));
            }

            pauseGradientTexture.Apply();
            return pauseGradientTexture;
        }

        private Sprite CreatePauseHoverSprite()
        {
            if (pauseHoverSprite != null) return pauseHoverSprite;

            // Ưu tiên lấy Sprite trực tiếp từ Assets/evo-dna/UI/Sprites.
            pauseHoverSprite = LoadPauseSprite("hover button");
            if (pauseHoverSprite != null) return pauseHoverSprite;

            // Fallback nếu asset chưa được tìm thấy.
            const int width = 128;
            const int height = 64;
            const float radius = 30f;
            pauseHoverTexture = new Texture2D(width, height, TextureFormat.RGBA32, false);
            pauseHoverTexture.name = "PauseMenuHoverFallback";
            pauseHoverTexture.wrapMode = TextureWrapMode.Clamp;
            pauseHoverTexture.filterMode = FilterMode.Bilinear;
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    bool inside = true;
                    if (x > width - radius)
                    {
                        float cy = y < radius ? radius : (y >= height - radius ? height - radius - 1 : y);
                        float dx = x - (width - radius);
                        float dy = y - cy;
                        inside = dx * dx + dy * dy <= radius * radius;
                    }
                    pauseHoverTexture.SetPixel(x, y, inside ? Color.white : new Color(1f, 1f, 1f, 0f));
                }
            }
            pauseHoverTexture.Apply();
            pauseHoverSprite = Sprite.Create(pauseHoverTexture, new Rect(0, 0, width, height),
                new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect,
                new Vector4(12f, 12f, 30f, 30f));
            return pauseHoverSprite;
        }

        private Sprite LoadPauseSprite(string namePart)
        {
#if UNITY_EDITOR
            const string spriteFolder = "Assets/evo-dna/UI/Sprites";
            string[] guids = AssetDatabase.FindAssets("t:Sprite", new[] { spriteFolder });
            for (int i = 0; i < guids.Length; i++)
            {
                string assetPath = AssetDatabase.GUIDToAssetPath(guids[i]);
                Sprite sprite = AssetDatabase.LoadAssetAtPath<Sprite>(assetPath);
                if (sprite != null && sprite.name.IndexOf(namePart, StringComparison.OrdinalIgnoreCase) >= 0)
                    return sprite;
            }
#endif
            // Bản build: nếu muốn dùng asset, đặt bản sao trong Assets/Resources/PauseUI.
            Sprite[] resourcesSprites = Resources.LoadAll<Sprite>("PauseUI");
            for (int i = 0; i < resourcesSprites.Length; i++)
            {
                if (resourcesSprites[i] != null && resourcesSprites[i].name.IndexOf(namePart, StringComparison.OrdinalIgnoreCase) >= 0)
                    return resourcesSprites[i];
            }
            return null;
        }

        private Font LoadPauseFont()
        {
#if UNITY_EDITOR
            const string fontFolder = "Assets/evo-dna/UI/Fonts";
            string[] guids = AssetDatabase.FindAssets("Chakra t:Font", new[] { fontFolder });
            for (int i = 0; i < guids.Length; i++)
            {
                string assetPath = AssetDatabase.GUIDToAssetPath(guids[i]);
                Font font = AssetDatabase.LoadAssetAtPath<Font>(assetPath);
                if (font != null && assetPath.IndexOf("chakra", StringComparison.OrdinalIgnoreCase) >= 0)
                    return font;
            }
#endif
            Font resourceFont = Resources.Load<Font>("PauseUI/Chakra_Petch");
            return resourceFont != null ? resourceFont : defaultFont;
        }

        private GameObject CreatePauseMenuItem(Transform parent, string label, Vector2 size, Action onClick, bool showEscHint = false)
        {
            GameObject item = new GameObject("PauseItem_" + label,
                typeof(RectTransform), typeof(Image), typeof(Button),
                typeof(LayoutElement), typeof(PauseMenuHoverEffect));
            item.transform.SetParent(parent, false);

            RectTransform rt = item.GetComponent<RectTransform>();
            rt.sizeDelta = size;

            LayoutElement layoutElement = item.GetComponent<LayoutElement>();
            layoutElement.minWidth = size.x;
            layoutElement.preferredWidth = size.x;
            layoutElement.minHeight = size.y;
            layoutElement.preferredHeight = size.y;
            layoutElement.flexibleWidth = 0f;
            layoutElement.flexibleHeight = 0f;

            Image background = item.GetComponent<Image>();
            background.sprite = CreatePauseHoverSprite();
            background.type = Image.Type.Sliced;
            background.color = new Color(0.62f, 0.91f, 0.86f, 0f);
            background.raycastTarget = true;

            Button button = item.GetComponent<Button>();
            button.transition = Selectable.Transition.None;
            button.targetGraphic = background;
            button.navigation = new Navigation { mode = Navigation.Mode.Automatic };
            button.onClick.AddListener(() => onClick?.Invoke());

            GameObject accent = new GameObject("HoverAccent", typeof(RectTransform), typeof(Image));
            accent.transform.SetParent(item.transform, false);
            RectTransform accentRt = accent.GetComponent<RectTransform>();
            accentRt.anchorMin = new Vector2(0f, 0f);
            accentRt.anchorMax = new Vector2(0f, 1f);
            accentRt.pivot = new Vector2(0f, 0.5f);
            accentRt.anchoredPosition = Vector2.zero;
            accentRt.sizeDelta = new Vector2(6f, 0f);
            Image accentImage = accent.GetComponent<Image>();
            accentImage.color = new Color(0.72f, 0.98f, 0.92f, 0f);
            accentImage.raycastTarget = false;

            Text labelText = CreateText("Label", item.transform,
                label,
                50, Color.white, TextAnchor.MiddleLeft);
            Font pauseFont = LoadPauseFont();
            if (pauseFont != null) labelText.font = pauseFont;

            RectTransform labelRt = labelText.GetComponent<RectTransform>();
            labelRt.offsetMin = new Vector2(10f, 0f);
            labelRt.offsetMax = new Vector2(-12f, 0f);
            labelText.fontSize = 50;
            labelText.fontStyle = FontStyle.Normal;
            labelText.raycastTarget = false;

            // Chỉ nút Tiếp tục (ESC) có màu chữ trạng thái bình thường #7CE6D6.
            // Màu và hiệu ứng hover vẫn được giữ nguyên như thiết kế hiện tại.
            Color normalLabelColor = showEscHint
                ? new Color(124f / 255f, 230f / 255f, 214f / 255f, 1f)
                : Color.white;

            item.GetComponent<PauseMenuHoverEffect>().Initialize(
                background, accentImage, labelText,
                new Color(0.62f, 0.91f, 0.86f, 0f),
                new Color(0.62f, 0.91f, 0.86f, 1f),
                normalLabelColor);

            return item;
        }

        // Popup xác nhận khi người chơi chọn "Game mới" trong Pause Menu.
        // Tạo popup xác nhận từ Prefab dùng chung, không dựng UI bằng code.
        private GameObject CreateConfirmationPopup(
            string popupName,
            string title,
            string message,
            string cancelLabel,
            string confirmLabel,
            Action onCancel,
            Action onConfirm)
        {
            if (popupTemplatePrefab == null)
            {
                Debug.LogError(
                    "[GameHUDManager] Chưa gán Popup_Template vào trường Popup Template Prefab.",
                    this);
                return null;
            }

            GameObject popup = Instantiate(popupTemplatePrefab, transform, false);
            popup.name = popupName;

            RectTransform popupRect = popup.GetComponent<RectTransform>();
            if (popupRect != null)
            {
                popupRect.anchorMin = Vector2.zero;
                popupRect.anchorMax = Vector2.one;
                popupRect.offsetMin = Vector2.zero;
                popupRect.offsetMax = Vector2.zero;
                popupRect.localScale = Vector3.one;
            }

            PopupUI popupUI = popup.GetComponent<PopupUI>();
            if (popupUI == null)
            {
                Debug.LogError(
                    $"[GameHUDManager] Prefab {popupTemplatePrefab.name} không có component PopupUI.",
                    popup);
                Destroy(popup);
                return null;
            }

            popupUI.Show(
                title,
                message,
                cancelLabel,
                confirmLabel,
                onCancel,
                onConfirm);

            popup.transform.SetAsLastSibling();
            popup.SetActive(false);
            return popup;
        }

        // Popup xác nhận khi người chơi chọn "Game mới" trong Pause Menu.
        private void BuildNewGameConfirmPopup()
        {
            if (newGameConfirmPopupRoot != null) return;

            newGameConfirmPopupRoot = CreateConfirmationPopup(
                "NewGameConfirmPopup",
                "XÁC NHẬN CHƠI GAME MỚI?",
                "Tiến trình của bạn sẽ không được lưu và chơi lại từ đầu",
                "HỦY",
                "XÁC NHẬN",
                CancelNewGame,
                ConfirmNewGame);
        }

        // Popup xác nhận khôi phục toàn bộ cài đặt về giá trị mặc định.
        // Popup được tạo trên HUD Canvas (sortingOrder cao) nên hiển thị phía trên SettingsCanvas.
        // Tạo popup Reset Settings bằng Prefab dùng chung.
        // Gán Popup_Template vào trường Popup Template Prefab trên Inspector.
        // Popup xác nhận khôi phục toàn bộ cài đặt về giá trị mặc định.
        private void BuildResetSettingsConfirmPopup()
        {
            if (resetSettingsConfirmPopupRoot != null) return;

            resetSettingsConfirmPopupRoot = CreateConfirmationPopup(
                "ResetSettingsConfirmPopup",
                "XÁC NHẬN KHÔI PHỤC MẶC ĐỊNH?",
                "",
                "HỦY",
                "XÁC NHẬN",
                CancelResetSettings,
                ConfirmResetSettings);
        }

        private void BindSceneSettingsActionButtons()
        {
            if (sceneSettingsCanvas == null)
                sceneSettingsCanvas = FindSceneSettingsCanvas();

            if (sceneSettingsCanvas == null)
            {
                Debug.LogError("[GameHUDManager] Không tìm thấy SettingsCanvas để bind nút Apply/Reset.", this);
                return;
            }

            // Đảm bảo các lớp ảnh phủ trang trí / độ sáng (Overlay / Effect / Vignette) không chắn chuột các nút trong SettingsCanvas
            Image[] allSettingsImages = sceneSettingsCanvas.GetComponentsInChildren<Image>(true);
            for (int i = 0; i < allSettingsImages.Length; i++)
            {
                Image img = allSettingsImages[i];
                if (img == null) continue;
                string imgName = img.gameObject.name.ToLowerInvariant();
                bool isDecorativeOverlay =
                    imgName.Contains("overlay") ||
                    imgName.Contains("effect") ||
                    imgName.Contains("vignette") ||
                    imgName.Contains("dark") ||
                    imgName.Contains("white") ||
                    imgName.Contains("frame");

                if (isDecorativeOverlay &&
                    img.GetComponent<Button>() == null &&
                    img.GetComponent<Slider>() == null &&
                    img.GetComponent<SettingsRowHoverEffect>() == null &&
                    img.GetComponent<SettingsCategoryItem>() == null)
                {
                    img.raycastTarget = false;
                }
            }

            Button[] buttons = sceneSettingsCanvas.GetComponentsInChildren<Button>(true);
            for (int i = 0; i < buttons.Length; i++)
            {
                Button button = buttons[i];
                if (button == null) continue;

                string objectName = button.gameObject.name ?? string.Empty;

                if (string.Equals(objectName, "Button_ResetDefaults", StringComparison.OrdinalIgnoreCase))
                {
                    button.onClick.RemoveListener(OpenResetSettingsConfirmPopup);
                    button.onClick.AddListener(OpenResetSettingsConfirmPopup);
                    Debug.Log("[GameHUDManager] Bound Reset Defaults button.", button);
                }
                else if (string.Equals(objectName, "Button_Apply", StringComparison.OrdinalIgnoreCase))
                {
                    button.onClick.RemoveListener(ApplySceneSettingsAndClose);
                    button.onClick.AddListener(ApplySceneSettingsAndClose);
                    Debug.Log("[GameHUDManager] Bound Apply button.", button);
                }
            }
        }

        private void OpenResetSettingsConfirmPopup()
        {
            if (resetSettingsConfirmPopupRoot == null)
                BuildResetSettingsConfirmPopup();

            if (resetSettingsConfirmPopupRoot == null) return;

            resetSettingsConfirmPopupRoot.transform.SetAsLastSibling();
            resetSettingsConfirmPopupRoot.SetActive(true);

            if (EventSystem.current != null)
                EventSystem.current.SetSelectedGameObject(null);

            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        public bool TryCloseResetSettingsPopup()
        {
            if (resetSettingsConfirmPopupRoot == null || !resetSettingsConfirmPopupRoot.activeSelf)
                return false;

            resetSettingsConfirmPopupRoot.SetActive(false);
            if (EventSystem.current != null)
                EventSystem.current.SetSelectedGameObject(null);
            return true;
        }

        private void CancelResetSettings()
        {
            if (resetSettingsConfirmPopupRoot != null)
                resetSettingsConfirmPopupRoot.SetActive(false);

            // Không thay đổi thông số; giữ nguyên trang Settings đang mở.
            if (sceneSettingsCanvas != null)
                sceneSettingsCanvas.SetActive(true);

            if (EventSystem.current != null)
                EventSystem.current.SetSelectedGameObject(null);
        }

        private void ConfirmResetSettings()
        {
            if (resetSettingsConfirmPopupRoot != null)
                resetSettingsConfirmPopupRoot.SetActive(false);

            GameFlowManager flow = GameFlowManager.Instance;
            if (flow == null)
            {
                Debug.LogError("[GameHUDManager] Không tìm thấy GameFlowManager để reset Settings.", this);
                return;
            }

            flow.ResetSettingsToDefault();
            RefreshSceneSettingsControllers();

            Debug.Log("[GameHUDManager] Đã xác nhận khôi phục toàn bộ cài đặt mặc định.", this);
        }

        private void ApplySceneSettingsAndClose()
        {
            GameFlowManager flow = GameFlowManager.Instance;
            if (flow == null) return;

            // Lưu và áp dụng thiết lập nhưng KHÔNG đóng Settings.
            // ApplyAndCloseSettings trong GameFlowManager phải chỉ lưu/áp dụng,
            // không được gọi CloseSettings().
            flow.ApplyAndCloseSettings();

            RefreshSettingsPanel(flow);
            RefreshSceneSettingsControllers();
            ShowApplySettingsSuccessPopup();
        }

        // Tạo thông báo thành công bằng chính Popup_Template đang dùng cho Reset.
        private void BuildApplySettingsSuccessPopup()
        {
            if (applySettingsSuccessPopupRoot != null) return;

            if (popupTemplatePrefab == null)
            {
                Debug.LogError(
                    "[GameHUDManager] Chưa gán Popup_Template vào trường Popup Template Prefab.",
                    this);
                return;
            }

            applySettingsSuccessPopupRoot =
                Instantiate(popupTemplatePrefab, transform, false);

            applySettingsSuccessPopupRoot.name = "ApplySettingsSuccessPopup";

            RectTransform popupRect =
                applySettingsSuccessPopupRoot.GetComponent<RectTransform>();

            if (popupRect != null)
            {
                popupRect.anchorMin = Vector2.zero;
                popupRect.anchorMax = Vector2.one;
                popupRect.offsetMin = Vector2.zero;
                popupRect.offsetMax = Vector2.zero;
                popupRect.localScale = Vector3.one;
            }

            PopupUI popupUI =
                applySettingsSuccessPopupRoot.GetComponent<PopupUI>();

            if (popupUI == null)
            {
                Debug.LogError(
                    "[GameHUDManager] Popup_Template không có component PopupUI.",
                    applySettingsSuccessPopupRoot);

                Destroy(applySettingsSuccessPopupRoot);
                applySettingsSuccessPopupRoot = null;
                return;
            }

            popupUI.ShowInfo(
                "ĐÃ ÁP DỤNG THÀNH CÔNG!",
                ""
            );

            applySettingsSuccessPopupRoot.transform.SetAsLastSibling();
            applySettingsSuccessPopupRoot.SetActive(false);
        }

        private void ShowApplySettingsSuccessPopup()
        {
            if (applySettingsSuccessPopupRoot == null)
                BuildApplySettingsSuccessPopup();

            if (applySettingsSuccessPopupRoot == null) return;

            applySettingsSuccessPopupRoot.transform.SetAsLastSibling();
            applySettingsSuccessPopupRoot.SetActive(true);

            if (EventSystem.current != null)
                EventSystem.current.SetSelectedGameObject(null);

            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        private void RefreshSceneSettingsControllers()
        {
            if (sceneSettingsCanvas == null)
                sceneSettingsCanvas = FindSceneSettingsCanvas();

            if (sceneSettingsCanvas == null) return;

            sceneSettingsCanvas.BroadcastMessage("RefreshValue", SendMessageOptions.DontRequireReceiver);
            sceneSettingsCanvas.BroadcastMessage("RefreshLabel", SendMessageOptions.DontRequireReceiver);
            sceneSettingsCanvas.BroadcastMessage("RefreshBrightness", SendMessageOptions.DontRequireReceiver);
            sceneSettingsCanvas.BroadcastMessage("RefreshUI", SendMessageOptions.DontRequireReceiver);

            // Cập nhật ngay giao diện Page_Controls
            sceneSettingsCanvas.BroadcastMessage("RefreshValues", SendMessageOptions.DontRequireReceiver);
        }

        private void CreateConfirmPopupButton(
            Transform parent, string objectName, string label,
            Vector2 position, Vector2 size, Color accentColor,
            Color hoverColor, Action onClick)
        {
            GameObject buttonObject = new GameObject(
                objectName, typeof(RectTransform), typeof(Image), typeof(Button));
            buttonObject.transform.SetParent(parent, false);

            RectTransform rt = buttonObject.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = position;
            rt.sizeDelta = size;

            Image background = buttonObject.GetComponent<Image>();
            background.color = new Color(0.005f, 0.008f, 0.008f, 1f);
            background.raycastTarget = true;

            Outline outline = buttonObject.AddComponent<Outline>();
            outline.effectColor = accentColor;
            outline.effectDistance = new Vector2(2f, -2f);

            Button button = buttonObject.GetComponent<Button>();
            button.transition = Selectable.Transition.None;
            button.onClick.AddListener(() => onClick?.Invoke());

            Text buttonLabel = CreateText(
                "Label", buttonObject.transform, label, 30,
                accentColor, TextAnchor.MiddleCenter);
            // Đồng bộ kiểu chữ của hai nút với Pause Menu.
            buttonLabel.font = LoadPauseFont();
            buttonLabel.fontStyle = FontStyle.Normal;
            buttonLabel.resizeTextForBestFit = true;
            buttonLabel.resizeTextMinSize = 24;
            buttonLabel.resizeTextMaxSize = 30;
            buttonLabel.horizontalOverflow = HorizontalWrapMode.Wrap;
            buttonLabel.verticalOverflow = VerticalWrapMode.Truncate;

            ConfirmPopupButtonHover hover =
                buttonObject.AddComponent<ConfirmPopupButtonHover>();
            hover.Initialize(background, outline, buttonLabel,
                accentColor, hoverColor);
        }

        private void OpenNewGameConfirmPopup()
        {
            if (newGameConfirmPopupRoot == null) return;

            newGameConfirmPopupRoot.transform.SetAsLastSibling();
            newGameConfirmPopupRoot.SetActive(true);

            if (EventSystem.current != null)
                EventSystem.current.SetSelectedGameObject(null);

            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        private void CancelNewGame()
        {
            if (newGameConfirmPopupRoot != null)
                newGameConfirmPopupRoot.SetActive(false);

            // Pause Menu vẫn giữ nguyên phía sau Popup.
            if (pauseMenuRoot != null)
                pauseMenuRoot.SetActive(true);

            if (EventSystem.current != null)
                EventSystem.current.SetSelectedGameObject(firstPauseMenuButton);
        }

        private void ConfirmNewGame()
        {
            if (newGameConfirmPopupRoot != null)
                newGameConfirmPopupRoot.SetActive(false);

            Time.timeScale = 1f;
            GameFlowManager.Instance.ReturnToMainMenu();
        }

        private void RestartCurrentScene()
        {
            Time.timeScale = 1f;
            SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
        }


        // Popup xác nhận khi người chơi chọn "Thoát" trong Pause Menu.
        // Popup xác nhận khi người chơi chọn "Thoát" trong Pause Menu.
        private void BuildExitConfirmPopup()
        {
            if (exitConfirmPopupRoot != null) return;

            exitConfirmPopupRoot = CreateConfirmationPopup(
                "ExitConfirmPopup",
                "XÁC NHẬN MUỐN THOÁT TRÒ CHƠI?",
                "",
                "HỦY",
                "XÁC NHẬN",
                CancelExit,
                ConfirmExit);
        }

        private void OpenExitConfirmPopup()
        {
            if (exitConfirmPopupRoot == null)
            {
                BuildExitConfirmPopup();
                if (exitConfirmPopupRoot == null) return;
            }

            // Ghi nhớ Popup được mở từ Pause Menu hay Main Menu.
            exitPopupOpenedFromPauseMenu =
                pauseMenuRoot != null && pauseMenuRoot.activeSelf;

            exitConfirmPopupRoot.transform.SetAsLastSibling();
            exitConfirmPopupRoot.SetActive(true);

            if (EventSystem.current != null)
                EventSystem.current.SetSelectedGameObject(null);

            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        private void CancelExit()
        {
            if (exitConfirmPopupRoot != null)
                exitConfirmPopupRoot.SetActive(false);

            // Chỉ bật lại Pause Menu nếu Popup được mở từ Pause Menu.
            // Nếu mở từ Main Menu, giữ nguyên Main Menu và không bật Pause Menu.
            if (pauseMenuRoot != null)
                pauseMenuRoot.SetActive(exitPopupOpenedFromPauseMenu);

            if (EventSystem.current != null)
            {
                EventSystem.current.SetSelectedGameObject(
                    exitPopupOpenedFromPauseMenu ? firstPauseMenuButton : null);
            }

            // Đưa trạng thái về mặc định để tránh ảnh hưởng lần mở Popup tiếp theo.
            exitPopupOpenedFromPauseMenu = false;

            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        private void ConfirmExit()
        {
            if (exitConfirmPopupRoot != null)
                exitConfirmPopupRoot.SetActive(false);

            exitPopupOpenedFromPauseMenu = false;
            QuitGame();
        }

        private void QuitGame()
        {
            Time.timeScale = 1f;
            Application.Quit();
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#endif
        }

        private void BuildSettingsScreen()
        {
            // Background Settings dùng ảnh PNG riêng, không còn phụ thuộc background của trang trước.
            settingsRoot = CreateFullScreenOverlay("SettingsScreen", Color.white);
            RectTransform settingsRootRect = settingsRoot.GetComponent<RectTransform>();
            settingsRootRect.anchorMin = Vector2.zero;
            settingsRootRect.anchorMax = Vector2.one;
            settingsRootRect.offsetMin = Vector2.zero;
            settingsRootRect.offsetMax = Vector2.zero;
            settingsRoot.transform.SetAsLastSibling();

            Image rootImage = settingsRoot.GetComponent<Image>();
            Sprite settingsBackground = LoadPauseSprite("Settings_Background");
            if (settingsBackground != null)
            {
                rootImage.sprite = settingsBackground;
                rootImage.type = Image.Type.Simple;
                rootImage.preserveAspect = false;
                rootImage.color = Color.white;
            }
            else
            {
                Debug.LogError("[EVO-DNA] Không tìm thấy Settings_Background.png trong Assets/evo-dna/UI/Sprites.");
                rootImage.color = Color.black;
            }
            rootImage.raycastTarget = true;

            // Logo góc phải.
            Sprite logo = LoadPauseSprite("Tên game");
            if (logo != null)
            {
                GameObject logoObj = new GameObject("SettingsLogo", typeof(RectTransform), typeof(Image));
                logoObj.transform.SetParent(settingsRoot.transform, false);
                RectTransform lrt = logoObj.GetComponent<RectTransform>();
                lrt.anchorMin = new Vector2(1f, 1f);
                lrt.anchorMax = new Vector2(1f, 1f);
                lrt.pivot = new Vector2(1f, 1f);
                lrt.anchoredPosition = new Vector2(-55f, -28f);
                lrt.sizeDelta = new Vector2(310f, 100f);
                Image li = logoObj.GetComponent<Image>();
                li.sprite = logo; li.preserveAspect = true; li.raycastTarget = false;
            }

            // Nút quay lại góc trái trên: icon và label có RectTransform riêng.
            GameObject back = new GameObject("SettingsBackButton", typeof(RectTransform), typeof(Button));
            back.transform.SetParent(settingsRoot.transform, false);
            RectTransform brt = back.GetComponent<RectTransform>();
            brt.anchorMin = new Vector2(0f, 1f);
            brt.anchorMax = new Vector2(0f, 1f);
            brt.pivot = new Vector2(0f, 1f);
            brt.anchoredPosition = new Vector2(55f, -48f);
            brt.sizeDelta = new Vector2(390f, 95f);
            Button backButton = back.GetComponent<Button>();
            backButton.transition = Selectable.Transition.None;
            backButton.onClick.AddListener(() => GameFlowManager.Instance.CloseSettings());

            GameObject backIcon = new GameObject("BackIcon", typeof(RectTransform), typeof(Image));
            backIcon.transform.SetParent(back.transform, false);
            RectTransform birt = backIcon.GetComponent<RectTransform>();
            birt.anchorMin = new Vector2(0f, 0.5f);
            birt.anchorMax = new Vector2(0f, 0.5f);
            birt.pivot = new Vector2(0f, 0.5f);
            birt.anchoredPosition = Vector2.zero;
            birt.sizeDelta = new Vector2(70f, 70f);
            Image backIconImage = backIcon.GetComponent<Image>();
            backIconImage.sprite = LoadPauseSprite("icon back");
            backIconImage.preserveAspect = true;
            backIconImage.raycastTarget = false;

            Text backLabel = CreateTextAt(back.transform, "BackLabel", "Quay lại [B]", 29,
                Color.white, new Vector2(220f, 0f), new Vector2(270f, 70f));
            RectTransform backLabelRect = backLabel.GetComponent<RectTransform>();
            backLabelRect.anchorMin = new Vector2(0f, 0.5f);
            backLabelRect.anchorMax = new Vector2(0f, 0.5f);
            backLabelRect.pivot = new Vector2(0f, 0.5f);
            backLabelRect.anchoredPosition = new Vector2(88f, 0f);
            backLabelRect.sizeDelta = new Vector2(280f, 70f);
            backLabel.alignment = TextAnchor.MiddleLeft;
            backLabel.font = LoadPauseFont();
            backLabel.fontStyle = FontStyle.Normal;

            // Khung nội dung bên phải dùng Rectangle 10.
            GameObject frame = new GameObject("SettingsContentFrame", typeof(RectTransform), typeof(Image));
            frame.transform.SetParent(settingsRoot.transform, false);
            RectTransform frt = frame.GetComponent<RectTransform>();
            frt.anchorMin = new Vector2(1f, 0.5f);
            frt.anchorMax = new Vector2(1f, 0.5f);
            frt.pivot = new Vector2(1f, 0.5f);
            frt.anchoredPosition = new Vector2(-70f, -5f);
            frt.sizeDelta = new Vector2(1290f, 670f);
            Image frameImage = frame.GetComponent<Image>();
            frameImage.sprite = LoadPauseSprite("Rectangle 10");
            frameImage.type = Image.Type.Simple;
            frameImage.preserveAspect = false;
            frameImage.color = Color.white;
            frameImage.raycastTarget = false;

            // Menu trái.
            string[] categories = { "Màn hình & Hiển thị", "Đồ họa", "Âm thanh", "Điều khiển" };
            float[] ys = { 292f, 192f, 92f, -8f };
            for (int i = 0; i < categories.Length; i++)
            {
                int page = i;
                GameObject cat = CreatePanel("SettingsCategory_" + i, settingsRoot.transform,
                    new Vector2(0f, 0.5f), new Vector2(270f, ys[i] - 5f), new Vector2(455f, 68f),
                    new Color(0f, 0f, 0f, 0.92f));
                Button cb = cat.AddComponent<Button>();
                cb.transition = Selectable.Transition.None;
                Text ct = CreateText("CategoryLabel", cat.transform, categories[i], 27,
                    new Color(0.48f, 0.91f, 0.84f, 1f), TextAnchor.MiddleLeft);
                RectTransform crt = ct.GetComponent<RectTransform>();
                crt.offsetMin = new Vector2(20f, 0f); crt.offsetMax = new Vector2(-8f, 0f);
                ct.font = LoadPauseFont();
                AddSettingsHover(cat, ct, page);
                cb.onClick.AddListener(() => SelectSettingsPage(page));
                settingsCategoryButtons.Add(cat);
            }

            // Hai nút dưới cùng.
            CreateSettingsActionButton(settingsRoot.transform, "[R] Khôi phục mặc định",
                new Vector2(-535f, 30f), new Vector2(380f, 76f),
                () => { GameFlowManager.Instance.ResetSettingsToDefault(); RefreshSettingsPanel(GameFlowManager.Instance); },
                false);
            CreateSettingsActionButton(settingsRoot.transform, "[ENTER] Áp dụng",
                new Vector2(-185f, 30f), new Vector2(280f, 76f),
                () => GameFlowManager.Instance.ApplyAndCloseSettings(), false);

            // Trang con đặt bên trong vùng khung, không tạo panel đục mới.
            BuildSettingsPages(frame.transform);
            SelectSettingsPage(0);
            settingsRoot.SetActive(false);
        }

        private void BuildSettingsPages(Transform parent)
        {
            // Nội dung nằm trong phần lòng khung; kích thước tham chiếu theo 1920x1080.
            BuildDisplaySettingsPage(parent);
            BuildGraphicsSettingsPage(parent);
            BuildAudioSettingsPage(parent);
        }

        private GameObject CreateSettingsPage(Transform parent, string name, string title)
        {
            GameObject page = new GameObject(name, typeof(RectTransform));
            page.transform.SetParent(parent, false);
            RectTransform rt = page.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0f, 0f); rt.anchorMax = new Vector2(1f, 1f);
            rt.offsetMin = new Vector2(42f, 42f); rt.offsetMax = new Vector2(-42f, -42f);
            // Không tạo tiêu đề lớn trong panel: ảnh thiết kế chỉ có các dòng setting.
            settingsPageRoots.Add(page);
            return page;
        }

        private void BuildDisplaySettingsPage(Transform parent)
        {
            GameObject page = CreateSettingsPage(parent, "Page_Display", "MÀN HÌNH & HIỂN THỊ");
            CreateSettingsStepper(page.transform, "Window Mode [Chế độ màn hình]", 250f,
                () => GameFlowManager.Instance.CycleWindowMode(-1), () => GameFlowManager.Instance.CycleWindowMode(1),
                () => GameFlowManager.Instance.WindowModeLabel);
            CreateSettingsStepper(page.transform, "Resolution [Độ phân giải]", 175f,
                () => GameFlowManager.Instance.CycleResolution(-1), () => GameFlowManager.Instance.CycleResolution(1),
                () => GameFlowManager.Instance.ResolutionLabel);
            CreateSettingsStepper(page.transform, "Vertical Sync [V-Sync]", 105f,
                () => GameFlowManager.Instance.ToggleVSync(), () => GameFlowManager.Instance.ToggleVSync(),
                () => GameFlowManager.Instance.VSyncEnabled ? "Bật (On)" : "Tắt (Off)");
            CreateSettingsSlider(page.transform, "Brightness [Độ sáng]", 35f,
                () => GameFlowManager.Instance.Brightness, v => GameFlowManager.Instance.SetBrightness(v), true);
        }

        private void BuildGraphicsSettingsPage(Transform parent)
        {
            GameObject page = CreateSettingsPage(parent, "Page_Graphics", "ĐỒ HỌA");
            CreateSettingsStepper(page.transform, "Quality Preset [Chất lượng đồ họa tổng]", 250f,
                () => GameFlowManager.Instance.CycleQualityPresetBy(-1), () => GameFlowManager.Instance.CycleQualityPresetBy(1),
                () => GameFlowManager.Instance.QualityLabel);
            CreateSettingsStepper(page.transform, "Shadow Quality [Chất lượng bóng đổ]", 180f,
                () => GameFlowManager.Instance.CycleShadowQuality(-1), () => GameFlowManager.Instance.CycleShadowQuality(1),
                () => GameFlowManager.Instance.ShadowQualityLabel);
        }

        private void BuildAudioSettingsPage(Transform parent)
        {
            GameObject page = CreateSettingsPage(parent, "Page_Audio", "ÂM THANH");
            CreateSettingsSlider(page.transform, "Master Volume [Âm lượng tổng]", 250f,
                () => GameFlowManager.Instance.MasterVolume, v => GameFlowManager.Instance.SetMasterVolume(v));
            CreateSettingsSlider(page.transform, "SFX / Ambience Volume [Hiệu ứng & Môi trường]", 165f,
                () => GameFlowManager.Instance.SfxVolume, v => GameFlowManager.Instance.SetSfxVolume(v));
            CreateSettingsSlider(page.transform, "Music Volume [Nhạc nền]", 80f,
                () => GameFlowManager.Instance.MusicVolume, v => GameFlowManager.Instance.SetMusicVolume(v));
            CreateSettingsSlider(page.transform, "Dialogue / Voice Volume [Giọng nói / Băng ghi âm]", -5f,
                () => GameFlowManager.Instance.DialogueVolume, v => GameFlowManager.Instance.SetDialogueVolume(v));
        }

        // Page_Controls được dựng thủ công trong SettingsCanvas của Scene.
        // Không tạo lại các thành phần Control Layout bằng code để tránh trùng UI.

        private void CreateSettingsStepper(Transform parent, string label, float y,
            Action previous, Action next, Func<string> getValue)
        {
            Text lbl = CreateTextAt(parent, "SettingLabel", label, 27, new Color(0.83f, 0.85f, 0.85f, 1f),
                new Vector2(-285f, y), new Vector2(650f, 58f));
            lbl.alignment = TextAnchor.MiddleLeft; lbl.font = LoadPauseFont(); lbl.fontStyle = FontStyle.Normal;
            Text value = CreateTextAt(parent, "SettingValue", getValue(), 27, Color.white,
                new Vector2(455f, y), new Vector2(250f, 58f));
            value.font = LoadPauseFont();
            CreateSettingsArrow(parent, "◀", new Vector2(300f, y), previous);
            CreateSettingsArrow(parent, "▶", new Vector2(610f, y), next);
            settingsDynamicLabels.Add(new SettingsDynamicLabel { text = value, getter = getValue });
        }


        private void CreateSettingsArrow(Transform parent, string label, Vector2 pos, Action action)
        {
            GameObject obj = CreatePanel("SettingsArrow_" + label, parent, new Vector2(0.5f, 0.5f), pos,
                new Vector2(58f, 54f), new Color(0f, 0f, 0f, 0f));
            Button b = obj.AddComponent<Button>(); b.transition = Selectable.Transition.None;
            b.onClick.AddListener(() => action?.Invoke());
            Text t = CreateText("Arrow", obj.transform, label, 28, Color.white, TextAnchor.MiddleCenter);
            t.font = LoadPauseFont();
        }

        private void CreateSettingsSlider(Transform parent, string label, float y, Func<float> getter,
            Action<float> setter, bool brightness = false)
        {
            Text lbl = CreateTextAt(parent, "SettingLabel", label, 27,
                new Color(0.83f, 0.85f, 0.85f, 1f), new Vector2(-300f, y), new Vector2(650f, 62f));
            lbl.alignment = TextAnchor.MiddleLeft; lbl.font = LoadPauseFont(); lbl.fontStyle = FontStyle.Normal;

            GameObject sliderObj = new GameObject("SettingSlider", typeof(RectTransform), typeof(Slider), typeof(Image));
            sliderObj.transform.SetParent(parent, false);
            RectTransform srt = sliderObj.GetComponent<RectTransform>();
            srt.anchorMin = new Vector2(0.5f, 0.5f); srt.anchorMax = new Vector2(0.5f, 0.5f);
            srt.anchoredPosition = new Vector2(300f, y); srt.sizeDelta = new Vector2(390f, 28f);
            sliderObj.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0f);
            Slider slider = sliderObj.GetComponent<Slider>();
            slider.minValue = 0f; slider.maxValue = 1f; slider.value = getter();
            GameObject track = CreatePanel("Track", sliderObj.transform, new Vector2(0.5f, 0.5f), Vector2.zero,
                new Vector2(360f, 4f), new Color(0.75f, 0.78f, 0.78f, 1f));
            GameObject fill = CreatePanel("Fill", track.transform, new Vector2(0f, 0.5f), Vector2.zero,
                new Vector2(180f, 4f), new Color(0.48f, 0.91f, 0.84f, 1f));
            GameObject handle = CreatePanel("Handle", sliderObj.transform, new Vector2(0.5f, 0.5f), Vector2.zero,
                new Vector2(18f, 18f), new Color(0.48f, 0.91f, 0.84f, 1f));
            slider.targetGraphic = handle.GetComponent<Image>();
            slider.fillRect = fill.GetComponent<RectTransform>();
            slider.handleRect = handle.GetComponent<RectTransform>();
            slider.direction = Slider.Direction.LeftToRight;
            Text percent = CreateTextAt(parent, "SettingPercent", Mathf.RoundToInt(getter() * 100f) + " %", 21,
                Color.white, new Vector2(555f, y), new Vector2(100f, 48f));
            percent.font = LoadPauseFont();
            slider.onValueChanged.AddListener(v => { setter(v); percent.text = Mathf.RoundToInt(v * 100f) + " %"; });
            settingsSliders.Add(slider);
            settingsSliderGetters.Add(getter);
            if (brightness) settingsBrightnessOverlay = GetOrCreateBrightnessOverlay();
        }

        private Image GetOrCreateBrightnessOverlay()
        {
            if (settingsBrightnessOverlay != null) return settingsBrightnessOverlay;
            GameObject go = new GameObject("SettingsBrightnessOverlay", typeof(RectTransform), typeof(Image));
            go.transform.SetParent(settingsRoot.transform, false);
            RectTransform rt = go.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = Vector2.zero; rt.offsetMax = Vector2.zero;
            go.transform.SetAsFirstSibling();
            Image img = go.GetComponent<Image>(); img.color = new Color(0f, 0f, 0f, 0f); img.raycastTarget = false;
            settingsBrightnessOverlay = img;
            return img;
        }

        private void CreateSettingsActionButton(Transform parent, string label, Vector2 pos, Vector2 size, Action action, bool red)
        {
            GameObject obj = CreatePanel("SettingsAction_" + label, parent, new Vector2(1f, 0f), pos, size,
                new Color(0.34f, 0.34f, 0.34f, 0.92f));
            Button b = obj.AddComponent<Button>(); b.transition = Selectable.Transition.None;
            b.onClick.AddListener(() => action?.Invoke());
            Text t = CreateText("Label", obj.transform, label, 22, Color.white, TextAnchor.MiddleCenter);
            t.font = LoadPauseFont();
            EventTrigger trigger = obj.AddComponent<EventTrigger>();
            trigger.triggers = new List<EventTrigger.Entry>();
            EventTrigger.Entry enter = new EventTrigger.Entry { eventID = EventTriggerType.PointerEnter };
            enter.callback.AddListener(_ => { obj.GetComponent<Image>().color = new Color(0.92f, 0.12f, 0.14f, 1f); t.color = Color.black; });
            trigger.triggers.Add(enter);
            EventTrigger.Entry exit = new EventTrigger.Entry { eventID = EventTriggerType.PointerExit };
            exit.callback.AddListener(_ => { obj.GetComponent<Image>().color = new Color(0.34f, 0.34f, 0.34f, 0.92f); t.color = Color.white; });
            trigger.triggers.Add(exit);
        }

        private void AddSettingsHover(GameObject obj, Text text, int page)
        {
            EventTrigger trigger = obj.GetComponent<EventTrigger>();
            if (trigger == null) trigger = obj.AddComponent<EventTrigger>();
            trigger.triggers ??= new List<EventTrigger.Entry>();
            EventTrigger.Entry enter = new EventTrigger.Entry { eventID = EventTriggerType.PointerEnter };
            enter.callback.AddListener(_ =>
            {
                if (page >= 0 && activeSettingsPage == page) return;
                Image categoryImage = obj.GetComponent<Image>();
                Sprite activeSprite = LoadPauseSprite("hover button");
                if (activeSprite != null)
                {
                    categoryImage.sprite = activeSprite;
                    categoryImage.color = Color.white;
                }
                else
                {
                    categoryImage.color = new Color(0.48f, 0.91f, 0.84f, 1f);
                }
                text.color = Color.black;
                text.fontStyle = FontStyle.Bold;
            });
            trigger.triggers.Add(enter);
            EventTrigger.Entry exit = new EventTrigger.Entry { eventID = EventTriggerType.PointerExit };
            exit.callback.AddListener(_ => UpdateSettingsCategoryVisuals());
            trigger.triggers.Add(exit);
        }

        private void SelectSettingsPage(int page)
        {
            activeSettingsPage = Mathf.Clamp(page, 0, settingsPageRoots.Count - 1);
            for (int i = 0; i < settingsPageRoots.Count; i++)
                settingsPageRoots[i].SetActive(i == activeSettingsPage);
            UpdateSettingsCategoryVisuals();
            RefreshSettingsPanel(GameFlowManager.Instance);
        }

        private void UpdateSettingsCategoryVisuals()
        {
            for (int i = 0; i < settingsCategoryButtons.Count; i++)
            {
                GameObject obj = settingsCategoryButtons[i];
                bool selected = i == activeSettingsPage;
                Image img = obj.GetComponent<Image>();
                Text txt = obj.GetComponentInChildren<Text>();
                Sprite activeSprite = LoadPauseSprite("hover button");
                img.sprite = selected ? activeSprite : null;
                img.type = Image.Type.Simple;
                img.color = selected && activeSprite != null
                    ? Color.white
                    : (selected ? new Color(0.48f, 0.91f, 0.84f, 1f) : new Color(0f, 0f, 0f, 0.92f));

                string[] categoryNames = { "MÀN HÌNH & HIỂN THỊ", "ĐỒ HỌA", "ÂM THANH", "ĐIỀU KHIỂN" };
                txt.text = selected ? categoryNames[i] : new[] { "Màn hình & Hiển thị", "Đồ họa", "Âm thanh", "Điều khiển" }[i];
                txt.color = selected ? Color.black : new Color(0.48f, 0.91f, 0.84f, 1f);
                txt.fontStyle = FontStyle.Bold;
            }
        }

        private Text CreateSettingStepperRow(Transform parent, string label, float yPos, Action onMinus, Action onPlus)
        {
            GameObject row = CreatePanel("Row_" + label, parent, new Vector2(0.5f, 0.5f), new Vector2(0f, yPos), new Vector2(560f, 46f), new Color(0.10f, 0.14f, 0.20f, 0.92f));
            Text lbl = CreateText("Lbl", row.transform, label, 16, Color.white, TextAnchor.MiddleLeft);
            RectTransform rt = lbl.GetComponent<RectTransform>();
            rt.offsetMin = new Vector2(16f, 0f);
            rt.offsetMax = new Vector2(-210f, 0f);

            CreateButton(row.transform, "-", new Vector2(130f, 0f), new Vector2(44f, 34f), onMinus, new Color(0.20f, 0.26f, 0.34f, 1f));
            Text val = CreateTextAt(row.transform, "Val", "100%", 16, new Color(0.45f, 0.96f, 0.84f, 1f), new Vector2(190f, 0f), new Vector2(80f, 34f));
            CreateButton(row.transform, "+", new Vector2(250f, 0f), new Vector2(44f, 34f), onPlus, new Color(0.20f, 0.26f, 0.34f, 1f));
            return val;
        }

        private Text CreateSettingToggleRow(Transform parent, string label, float yPos, Action onToggle)
        {
            GameObject row = CreatePanel("Row_" + label, parent, new Vector2(0.5f, 0.5f), new Vector2(0f, yPos), new Vector2(560f, 46f), new Color(0.10f, 0.14f, 0.20f, 0.92f));
            Text lbl = CreateText("Lbl", row.transform, label, 16, Color.white, TextAnchor.MiddleLeft);
            RectTransform rt = lbl.GetComponent<RectTransform>();
            rt.offsetMin = new Vector2(16f, 0f);
            rt.offsetMax = new Vector2(-210f, 0f);

            GameObject toggleBtn = CreatePanel("ToggleBtn", row.transform, new Vector2(0.5f, 0.5f), new Vector2(190f, 0f), new Vector2(164f, 34f), new Color(0.16f, 0.36f, 0.46f, 1f));
            toggleBtn.AddComponent<Button>().onClick.AddListener(() => onToggle?.Invoke());
            return CreateText("Val", toggleBtn.transform, "BẬT", 15, Color.white, TextAnchor.MiddleCenter);
        }

        private void BuildGameOverScreen()
        {
            gameOverRoot = CreateFullScreenOverlay("GameOverScreen", new Color(0.14f, 0.02f, 0.03f, 0.92f));

            GameObject card = CreatePanel("GameOverCard", gameOverRoot.transform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(520f, 340f), new Color(0.07f, 0.04f, 0.05f, 0.96f));
            CreateTextAt(card.transform, "DeadTitle", "BẠN ĐÃ CHẾT", 44, new Color(0.96f, 0.26f, 0.26f, 1f), new Vector2(0f, 96f), new Vector2(460f, 64f));
            CreateTextAt(card.transform, "DeadSub", "Các vật phẩm chưa lưu kể từ Checkpoint gần nhất sẽ quay về vị trí cũ.", 15, new Color(0.84f, 0.80f, 0.82f, 1f), new Vector2(0f, 34f), new Vector2(460f, 44f));

            CreateButton(card.transform, "TẢI LẠI CHECKPOINT", new Vector2(0f, -38f), new Vector2(320f, 50f), () => GameFlowManager.Instance.ReloadFromCheckpoint(), new Color(0.16f, 0.48f, 0.32f, 1f));
            CreateButton(card.transform, "VỀ MÀN HÌNH CHÍNH", new Vector2(0f, -104f), new Vector2(320f, 48f), () => GameFlowManager.Instance.ReturnToMainMenu(), new Color(0.45f, 0.16f, 0.16f, 1f));

            gameOverRoot.SetActive(false);
        }

        private void BuildSaveSlotsPopup()
        {
            saveSlotsPopupRoot = CreateFullScreenOverlay("SaveSlotsPopup", new Color(0.01f, 0.02f, 0.035f, 0.80f));

            GameObject card = CreatePanel("SaveSlotsCard", saveSlotsPopupRoot.transform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(680f, 470f), new Color(0.055f, 0.08f, 0.115f, 0.98f));
            AddPanelOutline(card, new Color(0.18f, 0.56f, 0.66f, 0.88f), 2f);

            GameObject accent = CreatePanel("TopAccent", card.transform, new Vector2(0.5f, 1f), new Vector2(0f, -2f), new Vector2(680f, 4f), new Color(0.24f, 0.84f, 0.92f, 1f));
            accent.GetComponent<Image>().raycastTarget = false;

            GameObject header = CreatePanel("Header", card.transform, new Vector2(0.5f, 1f), new Vector2(0f, -44f), new Vector2(632f, 64f), new Color(0.09f, 0.13f, 0.19f, 1f));
            AddPanelOutline(header, new Color(0.16f, 0.30f, 0.40f, 0.8f), 1f);

            saveSlotsTitleText = CreateText("Title", header.transform, "LƯU / TẢI TIẾN TRÌNH (3 KHE LƯU)", 20, new Color(0.92f, 0.97f, 1f, 1f), TextAnchor.MiddleCenter);
            RectTransform tRt = saveSlotsTitleText.GetComponent<RectTransform>();
            tRt.offsetMin = new Vector2(12f, 24f);
            tRt.offsetMax = new Vector2(-12f, -4f);

            saveSlotsSubtitleText = CreateText("Subtitle", header.transform, "Chọn khe lưu trữ dữ liệu JSON", 13, new Color(0.62f, 0.78f, 0.88f, 1f), TextAnchor.MiddleCenter);
            saveSlotsSubtitleText.fontStyle = FontStyle.Normal;
            RectTransform sRt = saveSlotsSubtitleText.GetComponent<RectTransform>();
            sRt.offsetMin = new Vector2(12f, 4f);
            sRt.offsetMax = new Vector2(-12f, -34f);

            for (int i = 0; i < SaveManager.MaxSlots; i++)
            {
                int slotNum = i + 1;
                float yPos = -136f - i * 94f;
                GameObject row = CreatePanel($"SaveSlotRow_{slotNum}", card.transform, new Vector2(0.5f, 1f), new Vector2(0f, yPos), new Vector2(632f, 80f), new Color(0.09f, 0.13f, 0.18f, 0.96f));
                AddPanelOutline(row, new Color(0.18f, 0.34f, 0.44f, 0.75f), 1.2f);

                Text infoTxt = CreateText("InfoText", row.transform, $"KHE {slotNum}", 15, Color.white, TextAnchor.MiddleLeft);
                infoTxt.lineSpacing = 1.25f;
                RectTransform iRt = infoTxt.GetComponent<RectTransform>();
                iRt.offsetMin = new Vector2(18f, 8f);
                iRt.offsetMax = new Vector2(-214f, -8f);
                saveSlotInfoTexts[i] = infoTxt;

                GameObject actionBtnObj = CreatePanel("ActionBtn", row.transform, new Vector2(1f, 0.5f), new Vector2(-148f, 0f), new Vector2(110f, 44f), new Color(0.13f, 0.48f, 0.34f, 1f));
                AddPanelOutline(actionBtnObj, new Color(0.28f, 0.80f, 0.56f, 0.75f), 1.2f);
                Button actBtn = actionBtnObj.AddComponent<Button>();
                ApplyButtonColorTint(actBtn, new Color(0.13f, 0.48f, 0.34f, 1f));
                AttachUiHoverSound(actionBtnObj);
                actBtn.onClick.AddListener(() =>
                {
                    AudioManager.Instance.PlayUiClick();
                    HandleSaveSlotAction(slotNum);
                });
                saveSlotActionButtons[i] = actBtn;
                saveSlotActionBtnLabels[i] = CreateText("Lbl", actionBtnObj.transform, "TẢI", 15, Color.white, TextAnchor.MiddleCenter);

                GameObject delBtnObj = CreatePanel("DeleteBtn", row.transform, new Vector2(1f, 0.5f), new Vector2(-48f, 0f), new Vector2(72f, 44f), new Color(0.46f, 0.16f, 0.16f, 1f));
                AddPanelOutline(delBtnObj, new Color(0.80f, 0.32f, 0.32f, 0.75f), 1.2f);
                Button delBtn = delBtnObj.AddComponent<Button>();
                ApplyButtonColorTint(delBtn, new Color(0.46f, 0.16f, 0.16f, 1f));
                AttachUiHoverSound(delBtnObj);
                delBtn.onClick.AddListener(() =>
                {
                    AudioManager.Instance.PlayUiClick();
                    HandleDeleteSaveSlot(slotNum);
                });
                CreateText("Lbl", delBtnObj.transform, "XÓA", 14, Color.white, TextAnchor.MiddleCenter);
                saveSlotDeleteBtnObjs[i] = delBtnObj;
            }

            GameObject closeBtn = CreateTopAnchoredButton(card.transform, "ĐÓNG [ESC]", new Vector2(0f, -424f), new Vector2(260f, 44f), CloseAllOverlayPopups, new Color(0.32f, 0.12f, 0.14f, 1f), 16);
            AddPanelOutline(closeBtn, new Color(0.76f, 0.28f, 0.30f, 0.75f), 1.2f);

            saveSlotsPopupRoot.SetActive(false);
        }

        private void BuildClawSlashOverlay()
        {
            clawSlashTexture = GenerateClawSlashTexture(512, 512);
            GameObject slashObj = new GameObject("InfiltratorClawSlashOverlay", typeof(RectTransform), typeof(RawImage));
            slashObj.transform.SetParent(transform, false);
            RectTransform rt = slashObj.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;

            clawSlashOverlayImage = slashObj.GetComponent<RawImage>();
            clawSlashOverlayImage.texture = clawSlashTexture;
            clawSlashOverlayImage.color = new Color(1f, 1f, 1f, 0f);
            clawSlashOverlayImage.raycastTarget = false;
            slashObj.SetActive(false);
        }

        private static Texture2D GenerateClawSlashTexture(int width, int height)
        {
            Texture2D tex = new Texture2D(width, height, TextureFormat.RGBA32, false);
            Color[] pixels = new Color[width * height];

            // 3 vết cào chéo song song màu đỏ thẫm đặc trưng của Infiltrator
            float[] offsets = { -0.14f, 0.0f, 0.14f };
            float[] widths = { 0.022f, 0.028f, 0.020f };

            for (int y = 0; y < height; y++)
            {
                float ny = (float)y / height;
                for (int x = 0; x < width; x++)
                {
                    float nx = (float)x / width;
                    float alpha = 0f;

                    // Đường chéo từ góc trên-phải xuống dưới-trái
                    float diag = nx - ny;
                    float along = (nx + ny) * 0.5f;
                    // Vuốt nhọn 2 đầu vết cào
                    float taper = Mathf.Sin(Mathf.Clamp01((along - 0.12f) / 0.76f) * Mathf.PI);

                    if (taper > 0.01f)
                    {
                        for (int c = 0; c < 3; c++)
                        {
                            float curve = Mathf.Sin(along * 7.5f + c * 1.4f) * 0.014f;
                            float dist = Mathf.Abs(diag - (offsets[c] + curve));
                            float halfW = widths[c] * taper;
                            if (dist < halfW)
                            {
                                float core = 1f - (dist / halfW);
                                alpha = Mathf.Max(alpha, Mathf.Pow(core, 0.65f));
                            }
                        }
                    }

                    pixels[y * width + x] = alpha > 0.01f
                        ? new Color(0.86f, 0.06f, 0.08f, alpha * 0.92f)
                        : Color.clear;
                }
            }

            tex.SetPixels(pixels);
            tex.Apply();
            return tex;
        }

        private void BuildCctvOverlay()
        {
            cctvOverlayRoot = CreateFullScreenOverlay("CctvMonitorOverlay", new Color(0.01f, 0.025f, 0.03f, 0.90f));

            GameObject frame = CreatePanel("CctvFrame", cctvOverlayRoot.transform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1060f, 680f), new Color(0.03f, 0.06f, 0.08f, 0.98f));
            AddPanelOutline(frame, new Color(0.22f, 0.80f, 0.76f, 0.90f), 2f);

            // Thanh tiêu đề CCTV trên cùng
            GameObject header = CreatePanel("HeaderBar", frame.transform, new Vector2(0.5f, 1f), new Vector2(0f, -28f), new Vector2(1036f, 44f), new Color(0.06f, 0.11f, 0.14f, 1f));
            cctvRecIndicatorText = CreateText("RecLabel", header.transform, "[ REC ]  HỆ THỐNG GIÁM SÁT AN NINH TẦNG 2", 16, new Color(1.0f, 0.24f, 0.22f, 1f), TextAnchor.MiddleLeft);
            RectTransform recRt = cctvRecIndicatorText.GetComponent<RectTransform>();
            recRt.offsetMin = new Vector2(16f, 0f);
            recRt.offsetMax = new Vector2(-380f, 0f);

            cctvCamTitleText = CreateText("CamLabel", header.transform, "CAM-01", 16, new Color(0.70f, 0.96f, 0.94f, 1f), TextAnchor.MiddleRight);
            RectTransform camRt = cctvCamTitleText.GetComponent<RectTransform>();
            camRt.offsetMin = new Vector2(400f, 0f);
            camRt.offsetMax = new Vector2(-16f, 0f);

            // Màn hình video RenderTexture trực tiếp
            GameObject screenBox = CreatePanel("FeedBox", frame.transform, new Vector2(0.5f, 1f), new Vector2(0f, -296f), new Vector2(960f, 466f), Color.black);
            AddPanelOutline(screenBox, new Color(0.16f, 0.54f, 0.52f, 0.85f), 1.5f);

            GameObject rawObj = new GameObject("LiveFeed", typeof(RectTransform), typeof(RawImage));
            rawObj.transform.SetParent(screenBox.transform, false);
            RectTransform rawRt = rawObj.GetComponent<RectTransform>();
            rawRt.anchorMin = Vector2.zero;
            rawRt.anchorMax = Vector2.one;
            rawRt.offsetMin = new Vector2(2f, 2f);
            rawRt.offsetMax = new Vector2(-2f, -2f);
            cctvFeedRawImage = rawObj.GetComponent<RawImage>();
            cctvFeedRawImage.color = new Color(0.88f, 1.0f, 0.94f, 1f);
            cctvFeedRawImage.raycastTarget = false;

            // Thanh cảnh báo sinh học
            GameObject statusBar = CreatePanel("StatusBanner", frame.transform, new Vector2(0.5f, 1f), new Vector2(0f, -552f), new Vector2(960f, 36f), new Color(0.05f, 0.16f, 0.14f, 0.90f));
            cctvStatusBannerBg = statusBar.GetComponent<Image>();
            cctvStatusBannerBg.raycastTarget = false;
            cctvStatusBannerText = CreateText("StatusText", statusBar.transform, "TRẠNG THÁI AN NINH: ĐANG QUÉT...", 15, new Color(0.42f, 0.96f, 0.72f, 1f), TextAnchor.MiddleCenter);

            // Hàng nút chọn Camera + nút Thoát ở dưới cùng
            float startX = -390f;
            for (int i = 0; i < MaxCctvButtons; i++)
            {
                int idx = i;
                GameObject btnObj = CreatePanel($"CamBtn_{i + 1}", frame.transform, new Vector2(0.5f, 0f), new Vector2(startX + i * 118f, 44f), new Vector2(106f, 42f), new Color(0.10f, 0.15f, 0.20f, 0.95f));
                AddPanelOutline(btnObj, new Color(0.24f, 0.72f, 0.74f, 0.75f), 1.2f);
                Button btn = btnObj.AddComponent<Button>();
                ApplyButtonColorTint(btn, new Color(0.10f, 0.15f, 0.20f, 0.95f));
                AttachUiHoverSound(btnObj);
                btn.onClick.AddListener(() => cctvOnSelectCamera?.Invoke(idx));

                cctvCamBtnObjs[i] = btnObj;
                cctvCamBtnBgs[i] = btnObj.GetComponent<Image>();
                cctvCamBtnLabels[i] = CreateText("Lbl", btnObj.transform, $"CAM-0{i + 1}", 14, Color.white, TextAnchor.MiddleCenter);
                btnObj.SetActive(false);
            }

            GameObject exitBtnObj = CreatePanel("CctvExitBtn", frame.transform, new Vector2(1f, 0f), new Vector2(-132f, 44f), new Vector2(216f, 42f), new Color(0.42f, 0.14f, 0.16f, 1f));
            AddPanelOutline(exitBtnObj, new Color(0.86f, 0.32f, 0.34f, 0.85f), 1.2f);
            Button exitBtn = exitBtnObj.AddComponent<Button>();
            ApplyButtonColorTint(exitBtn, new Color(0.42f, 0.14f, 0.16f, 1f));
            AttachUiHoverSound(exitBtnObj);
            exitBtn.onClick.AddListener(() =>
            {
                AudioManager.Instance.PlayUiClick();
                if (cctvOnCloseRequested != null) cctvOnCloseRequested.Invoke();
                else CloseCctvOverlay();
            });
            CreateText("Lbl", exitBtnObj.transform, "THOÁT CCTV [E / ESC]", 14, Color.white, TextAnchor.MiddleCenter);

            Text hint = CreateText("Hint", frame.transform, "Phím [A / D] hoặc [1-6] để chuyển góc Camera | Camera hồng ngoại soi được bóng mờ của Quái Tàng Hình", 13, new Color(0.62f, 0.78f, 0.82f, 0.9f), TextAnchor.MiddleCenter);
            RectTransform hRt = hint.GetComponent<RectTransform>();
            hRt.anchorMin = new Vector2(0f, 0f);
            hRt.anchorMax = new Vector2(1f, 0f);
            hRt.offsetMin = new Vector2(20f, 2f);
            hRt.offsetMax = new Vector2(-20f, 22f);

            cctvOverlayRoot.SetActive(false);
        }

        private void BuildPasscodePopup()
        {
            // Nền phủ mờ toàn màn hình để tâm ngắm và khung cảnh phía sau không lọt qua bảng số
            passcodePopupRoot = CreateFullScreenOverlay("PasscodePopup", new Color(0.01f, 0.02f, 0.035f, 0.76f));

            // Thân bảng khóa kim loại tối có viền cyan mảnh sắc nét
            GameObject card = CreatePanel("PasscodeCard", passcodePopupRoot.transform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(436f, 584f), new Color(0.055f, 0.075f, 0.105f, 0.98f));
            AddPanelOutline(card, new Color(0.18f, 0.54f, 0.66f, 0.85f), 2f);

            // Vạch nhấn trên cùng
            GameObject topAccent = CreatePanel("TopAccent", card.transform, new Vector2(0.5f, 1f), new Vector2(0f, -2f), new Vector2(436f, 4f), new Color(0.24f, 0.82f, 0.90f, 1f));
            topAccent.GetComponent<Image>().raycastTarget = false;

            // Thanh tiêu đề + Đèn LED báo trạng thái
            GameObject titleObj = CreatePanel("TitleBar", card.transform, new Vector2(0.5f, 1f), new Vector2(0f, -38f), new Vector2(386f, 52f), new Color(0.09f, 0.13f, 0.19f, 1f));
            AddPanelOutline(titleObj, new Color(0.16f, 0.28f, 0.38f, 0.85f), 1f);

            GameObject ledObj = CreatePanel("StatusLed", titleObj.transform, new Vector2(0f, 0.5f), new Vector2(22f, 0f), new Vector2(12f, 12f), new Color(0.32f, 0.92f, 0.72f, 1f));
            passcodeLedImage = ledObj.GetComponent<Image>();
            passcodeLedImage.raycastTarget = false;

            passcodeTitleText = CreateText("TitleText", titleObj.transform, "BẢNG KHÓA AN NINH", 18, new Color(0.92f, 0.97f, 1f, 1f), TextAnchor.MiddleLeft);
            RectTransform ptRt = passcodeTitleText.GetComponent<RectTransform>();
            ptRt.offsetMin = new Vector2(42f, 22f);
            ptRt.offsetMax = new Vector2(-12f, -2f);

            passcodeSubtitleText = CreateText("SubtitleText", titleObj.transform, "CỬA PHÒNG KHỞI ĐẦU", 12, new Color(0.58f, 0.74f, 0.84f, 1f), TextAnchor.MiddleLeft);
            passcodeSubtitleText.fontStyle = FontStyle.Normal;
            RectTransform psRt = passcodeSubtitleText.GetComponent<RectTransform>();
            psRt.offsetMin = new Vector2(42f, 3f);
            psRt.offsetMax = new Vector2(-12f, -30f);

            // Màn hình LCD hiển thị mã số
            GameObject screenObj = CreatePanel("CodeScreen", card.transform, new Vector2(0.5f, 1f), new Vector2(0f, -110f), new Vector2(386f, 70f), new Color(0.015f, 0.038f, 0.045f, 1f));
            AddPanelOutline(screenObj, new Color(0.14f, 0.46f, 0.52f, 0.85f), 1.5f);
            passcodeScreenText = CreateText("ScreenText", screenObj.transform, "-  -  -  -  -", 34, new Color(0.32f, 0.96f, 0.68f, 1f), TextAnchor.MiddleCenter);

            // Dòng trạng thái dưới màn hình LCD
            GameObject statusObj = CreatePanel("StatusBar", card.transform, new Vector2(0.5f, 1f), new Vector2(0f, -162f), new Vector2(386f, 26f), Color.clear);
            statusObj.GetComponent<Image>().raycastTarget = false;
            passcodeStatusText = CreateText("StatusText", statusObj.transform, "NHẬP MẬT MÃ 5 CHỮ SỐ ĐỂ MỞ CỬA", 13, new Color(0.65f, 0.90f, 0.98f, 1f), TextAnchor.MiddleCenter);

            // Đường ngăn cách mảnh giữa màn hình và bàn phím
            GameObject divider = CreatePanel("Divider", card.transform, new Vector2(0.5f, 1f), new Vector2(0f, -182f), new Vector2(386f, 2f), new Color(0.14f, 0.24f, 0.34f, 0.85f));
            divider.GetComponent<Image>().raycastTarget = false;

            // Lưới phím 3x4 căn theo mép trên để đảm bảo khoảng cách đều và tuyệt đối không đè nút
            string[] keys = { "1", "2", "3", "4", "5", "6", "7", "8", "9", "XÓA", "0", "OK" };
            for (int i = 0; i < keys.Length; i++)
            {
                int row = i / 3;
                int col = i % 3;
                float x = (col - 1) * 134f;
                float y = -222f - row * 70f;
                string keyLabel = keys[i];

                Color btnColor = keyLabel == "OK" ? new Color(0.11f, 0.44f, 0.27f, 1f)
                               : keyLabel == "XÓA" ? new Color(0.48f, 0.18f, 0.14f, 1f)
                               : new Color(0.12f, 0.17f, 0.24f, 1f);
                Color borderColor = keyLabel == "OK" ? new Color(0.28f, 0.80f, 0.50f, 0.75f)
                                  : keyLabel == "XÓA" ? new Color(0.84f, 0.36f, 0.28f, 0.75f)
                                  : new Color(0.24f, 0.36f, 0.48f, 0.75f);

                GameObject keyBtn = CreateTopAnchoredButton(card.transform, keyLabel, new Vector2(x, y), new Vector2(118f, 58f), () =>
                {
                    if (keyLabel == "XÓA") onClearClicked?.Invoke();
                    else if (keyLabel == "OK") onSubmitClicked?.Invoke();
                    else onDigitClicked?.Invoke(keyLabel[0]);
                }, btnColor, keyLabel.Length == 1 ? 22 : 17, playDefaultClickSound: false);
                AddPanelOutline(keyBtn, borderColor, 1.2f);
            }

            // Nút Đóng tách biệt hẳn phía dưới (cách hàng cuối 42px)
            GameObject closeBtn = CreateTopAnchoredButton(card.transform, "ĐÓNG [ESC]", new Vector2(0f, -526f), new Vector2(386f, 44f), () => onCloseClicked?.Invoke(), new Color(0.32f, 0.11f, 0.13f, 1f), 16);
            AddPanelOutline(closeBtn, new Color(0.76f, 0.28f, 0.30f, 0.75f), 1.2f);

            passcodePopupRoot.SetActive(false);
        }

        private GameObject CreateFullScreenOverlay(string name, Color bgColor)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(transform, false);
            RectTransform rt = go.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            go.GetComponent<Image>().color = bgColor;
            return go;
        }

        private Text CreateTextAt(Transform parent, string name, string content, int fontSize, Color color, Vector2 pos, Vector2 size)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(Text));
            go.transform.SetParent(parent, false);
            RectTransform rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;

            Text txt = go.GetComponent<Text>();
            txt.font = defaultFont;
            txt.text = content;
            txt.fontSize = fontSize;
            txt.fontStyle = FontStyle.Bold;
            txt.color = color;
            txt.alignment = TextAnchor.MiddleCenter;
            txt.raycastTarget = false;
            return txt;
        }

        private Texture2D GenerateBackpackIconTexture()
        {
            const int size = 32;
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.filterMode = FilterMode.Point;

            Color clear = new Color(0f, 0f, 0f, 0f);
            Color body = new Color(0.25f, 0.72f, 0.56f, 1f);
            Color dark = new Color(0.12f, 0.38f, 0.30f, 1f);
            Color buckle = new Color(1f, 0.88f, 0.42f, 1f);

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    Color c = clear;
                    if (y >= 24 && y <= 28 && x >= 11 && x <= 20 && (y >= 27 || x <= 12 || x >= 19)) c = dark;
                    if (y >= 4 && y <= 24 && x >= 6 && x <= 25) c = body;
                    if ((y == 4 || y == 24) && x >= 6 && x <= 25) c = dark;
                    if ((x == 6 || x == 25) && y >= 4 && y <= 24) c = dark;
                    if (y >= 16 && y <= 17 && x >= 7 && x <= 24) c = dark;
                    if (y >= 7 && y <= 13 && x >= 10 && x <= 21) c = dark;
                    if (y >= 15 && y <= 18 && x >= 14 && x <= 17) c = buckle;
                    tex.SetPixel(x, y, c);
                }
            }

            tex.Apply();
            return tex;
        }

        private GameObject CreatePanel(string name, Transform parent, Vector2 anchor, Vector2 anchoredPos, Vector2 size, Color bgColor)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            RectTransform rt = go.AddComponent<RectTransform>();
            rt.anchorMin = anchor;
            rt.anchorMax = anchor;
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = anchoredPos;
            rt.sizeDelta = size;

            Image img = go.AddComponent<Image>();
            img.color = bgColor;
            return go;
        }

        private Text CreateText(string name, Transform parent, string content, int fontSize, Color color, TextAnchor alignment)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            RectTransform rt = go.AddComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;

            Text txt = go.AddComponent<Text>();
            txt.font = defaultFont;
            txt.text = content;
            txt.fontSize = fontSize;
            txt.fontStyle = FontStyle.Bold;
            txt.color = color;
            txt.alignment = alignment;
            txt.raycastTarget = false;
            return txt;
        }

        private void CreateButton(Transform parent, string label, Vector2 anchoredPos, Vector2 size, Action onClick, Color bgColor)
        {
            GameObject btnObj = CreatePanel($"Btn_{label}", parent, new Vector2(0.5f, 0.5f), anchoredPos, size, bgColor);
            Button btn = btnObj.AddComponent<Button>();
            ApplyButtonColorTint(btn, bgColor);
            AttachUiHoverSound(btnObj);
            btn.onClick.AddListener(() =>
            {
                AudioManager.Instance.PlayUiClick();
                onClick?.Invoke();
            });
            CreateText("Label", btnObj.transform, label, 17, Color.white, TextAnchor.MiddleCenter);
        }

        private GameObject CreateTopAnchoredButton(Transform parent, string label, Vector2 anchoredPos, Vector2 size, Action onClick, Color bgColor, int fontSize = 17, bool playDefaultClickSound = true)
        {
            GameObject btnObj = CreatePanel($"Btn_{label}", parent, new Vector2(0.5f, 1f), anchoredPos, size, bgColor);
            Button btn = btnObj.AddComponent<Button>();
            ApplyButtonColorTint(btn, bgColor);
            AttachUiHoverSound(btnObj);
            btn.onClick.AddListener(() =>
            {
                if (playDefaultClickSound) AudioManager.Instance.PlayUiClick();
                onClick?.Invoke();
            });
            CreateText("Label", btnObj.transform, label, fontSize, Color.white, TextAnchor.MiddleCenter);
            return btnObj;
        }

        private static void AttachUiHoverSound(GameObject target)
        {
            if (target == null) return;
            EventTrigger trigger = target.AddComponent<EventTrigger>();
            EventTrigger.Entry enterEntry = new EventTrigger.Entry { eventID = EventTriggerType.PointerEnter };
            enterEntry.callback.AddListener(_ =>
            {
                if (AudioManager.HasInstance) AudioManager.Instance.PlayUiHover();
            });
            trigger.triggers.Add(enterEntry);
        }

        private static void ApplyButtonColorTint(Button btn, Color baseColor)
        {
            ColorBlock cb = btn.colors;
            cb.colorMultiplier = 1.2f;
            cb.normalColor = new Color(0.86f, 0.86f, 0.88f, 1f);
            cb.highlightedColor = Color.white;
            cb.pressedColor = new Color(0.66f, 0.70f, 0.75f, 1f);
            cb.selectedColor = new Color(0.94f, 0.96f, 1f, 1f);
            cb.fadeDuration = 0.08f;
            btn.colors = cb;
        }

        private static void AddPanelOutline(GameObject target, Color outlineColor, float thickness = 1.5f)
        {
            if (target == null) return;
            Outline outline = target.AddComponent<Outline>();
            outline.effectColor = outlineColor;
            outline.effectDistance = new Vector2(thickness, -thickness);
        }
    }


    /// <summary>
    /// Hover riêng cho hai nút xác nhận Game mới.
    /// Normal: nền đen, chữ màu nhấn và viền phát sáng.
    /// Hover: nền màu nhấn, chữ đen đậm và ẩn viền.
    /// </summary>
    public sealed class ConfirmPopupButtonHover : MonoBehaviour,
        IPointerEnterHandler, IPointerExitHandler, ISelectHandler, IDeselectHandler
    {
        private Image background;
        private Outline outline;
        private Text label;
        private Color accentColor;
        private Color hoverColor;
        private bool pointerInside;
        private bool selected;

        public void Initialize(Image bg, Outline border, Text text,
            Color normalAccent, Color activeColor)
        {
            background = bg;
            outline = border;
            label = text;
            accentColor = normalAccent;
            hoverColor = activeColor;
            ApplyNormal();
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            pointerInside = true;
            ApplyHover();
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            pointerInside = false;
            if (selected) ApplyHover();
            else ApplyNormal();
        }

        public void OnSelect(BaseEventData eventData)
        {
            selected = true;
            ApplyHover();
        }

        public void OnDeselect(BaseEventData eventData)
        {
            selected = false;
            if (pointerInside) ApplyHover();
            else ApplyNormal();
        }

        private void OnDisable()
        {
            pointerInside = false;
            selected = false;
            ApplyNormal();
        }

        private void ApplyNormal()
        {
            if (background != null)
                background.color = new Color(0.005f, 0.008f, 0.008f, 1f);
            if (outline != null)
                outline.enabled = true;
            if (label != null)
            {
                label.color = accentColor;
                label.fontStyle = FontStyle.Normal;
            }
        }

        private void ApplyHover()
        {
            if (background != null)
                background.color = hoverColor;
            if (outline != null)
                outline.enabled = false;
            if (label != null)
            {
                label.color = Color.black;
                label.fontStyle = FontStyle.Bold;
            }
        }
    }

    /// <summary>
    /// Hiệu ứng hover/selected cho các lựa chọn trong Pause Menu.
    /// </summary>
    public sealed class PauseMenuHoverEffect : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, ISelectHandler, IDeselectHandler
    {
        private Image background;
        private Image accent;
        private Text label;
        private Color normalBackground;
        private Color activeBackground;
        private bool pointerInside;
        private bool keyboardSelected;
        private RectTransform labelRect;
        private Vector2 labelStartPosition;

        private Color normalLabelColor = Color.white;

        public void Initialize(
            Image bg,
            Image accentImage,
            Text labelText,
            Color normal,
            Color active,
            Color normalTextColor = default)
        {
            background = bg;
            normalLabelColor = normalTextColor.a > 0f ? normalTextColor : Color.white;
            accent = accentImage;
            label = labelText;
            labelRect = labelText != null ? labelText.rectTransform : null;
            if (labelRect != null) labelStartPosition = labelRect.anchoredPosition;
            normalBackground = normal;
            activeBackground = active;
            RefreshVisual();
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
            keyboardSelected = true;
            RefreshVisual();
        }

        public void OnDeselect(BaseEventData eventData)
        {
            keyboardSelected = false;
            RefreshVisual();
        }

        private void OnDisable()
        {
            pointerInside = false;
            keyboardSelected = false;
            RefreshVisual();
        }

        private void RefreshVisual()
        {
            bool active = pointerInside || keyboardSelected;
            if (background != null) background.color = active ? activeBackground : normalBackground;
            if (accent != null) accent.color = active
                ? new Color(0.72f, 0.98f, 0.92f, 1f)
                : new Color(0.72f, 0.98f, 0.92f, 0f);
            if (label != null)
            {
                label.color = active
                    ? new Color(0.035f, 0.055f, 0.055f, 1f)
                    : normalLabelColor;
                label.fontStyle = active ? FontStyle.Bold : FontStyle.Normal;
            }
            // Đồng bộ hiệu ứng hover Main Menu: nội dung trượt sang phải 40px.
            if (labelRect != null)
                labelRect.anchoredPosition = labelStartPosition + (active ? new Vector2(40f, 0f) : Vector2.zero);
        }
    }
}
