using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.UI;
using UnityEngine.SceneManagement;
using UnityEngine.Video;
using TMPro;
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
    /// Bộ điều phối UI gameplay: bind các HUD đã thiết kế trong Scene và quản lý popup/game flow còn dùng code:
    /// - Luồng màn hình: Main Menu, Pause Menu (Esc), Settings, Game Over.
    /// - HUD: Thanh máu & Stamina (dưới trái), Thanh hành trang 9 ô [1-9] (giữa dưới),
    ///   Vũ khí (Scene) + Ô năng lực DNA [X] (code) + Pin đèn pin (Scene, dưới phải), Mắt phát hiện & Thanh tiến trình (giữa),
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
        private Component promptText;
        private string lastPromptValue = string.Empty;

        private GameObject detectionEyePanel;
        private Text detectionEyeText;
        private Image detectionEyeBg;
        private int lastAlertLevel = -1;

        private GameObject actionProgressPanel;
        private Component actionProgressLabel;
        private Image actionProgressFill;

        private GameObject notificationPanel;
        private Component notificationText;
        private float notificationTimer;
        private string lastNotificationValue = string.Empty;

        // Crosshair được thiết kế sẵn trong GameplayHUD_Canvas của Scene.
        private Image sceneCrosshairImage;

        // Bottom-Left: HP & Stamina Bars được bind từ GameplayHUD_Canvas trong Scene.
        private Image hpFillBar;
        // Dùng Component để hỗ trợ cả Legacy Text và TextMeshProUGUI.
        private Component hpValueText;
        private Image staminaFillBar;
        private float cachedHpRatio = 1f;

        // Bottom-Center: Always-visible 9-Slot Hotbar [1-9] (GDD Table 5.1)
        private readonly Image[] hotbarSlotBgs = new Image[9];
        private readonly Image[] hotbarSlotIcons = new Image[9];
        // Hỗ trợ cả TextMeshProUGUI và Legacy Text trong UI thiết kế sẵn.
        private readonly Component[] hotbarSlotTexts = new Component[9];
        // Nhãn viết tắt dự phòng khi vật phẩm chưa được gán Sprite PNG.
        private readonly Text[] hotbarFallbackLabels = new Text[9];
        private readonly string[] hotbarSlotItemIds = new string[9];
        private bool usingSceneHotbar;

        [Serializable]
        private class HotbarIconMapping
        {
            [Tooltip("Nhập Item ID chính xác để gán icon riêng cho từng vật phẩm. Để trống nếu muốn dùng mapping chung theo Category.")]
            public string itemId;
            [Tooltip("Category dùng làm icon dự phòng khi Item ID không có mapping riêng.")]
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
        private Component weaponText;
        private string lastWeaponValue = string.Empty;

        private GameObject abilityPanel;
        private Image abilityBgImage;
        private Text abilityTitleText;
        private Text abilityStatusText;

        private GameObject batteryPanel;
        private readonly Image[] batteryBars = new Image[4];
        // Lưu màu thiết kế trong Inspector để code không tự đổi màu pin đang hoạt động.
        private readonly Color[] batteryBarOriginalColors = new Color[4];
        private Component batteryReserveText;
        private FlashlightBattery boundBattery;
        private FlashlightController boundFlashlight;
        private int lastBatteryBarCount = -1;
        private int lastReserveBatteryCount = -1;

        // Top-left Objective HUD
        private GameObject objectivePanel;
        private Component objectiveText;
        private string lastObjectiveValue = string.Empty;
        private float objectiveAutoHideTimer;

        // Top-right HUD buttons + Extended Inventory / Documents Popup
        private Component bagBadgeText;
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

        // Inventory UI được dựng trực tiếp trong Scene (không tạo popup trùng bằng code).
        private Transform sceneInventoryCanvas;
        private Transform sceneHotbarRoot;
        private readonly List<GameObject> sceneInventorySlots = new List<GameObject>(9);
        private readonly List<Image> sceneInventorySlotIcons = new List<Image>(9);
        private readonly List<Component> sceneInventorySlotCounts = new List<Component>(9);
        private readonly List<Image> sceneInventorySelectionBorders = new List<Image>(9);
        private Component sceneItemNameText;
        private Component sceneItemQuantityText;
        private Component sceneItemDescriptionText;
        private ScrollRect sceneItemDescriptionScroll;
        private Image sceneItemPreviewImage;
        private readonly List<Button> sceneInventorySlotButtons = new List<Button>(9);
        private bool showingDocumentsTab;
        private int selectedInventoryDetailIndex = -1;
        private int selectedDocumentDetailIndex = -1;
        private readonly List<GameObject> sceneHudObjectsHiddenForInventory = new List<GameObject>();

        // Lưu nguyên trạng thái thiết kế của hai tab trong Scene để hoán đổi,
        // không tự đặt lại font size, font style, màu hoặc kích thước.
        private class InventoryTabVisualState
        {
            public Sprite sprite;
            public Color imageColor;
            public Vector2 sizeDelta;
            public Vector2 anchoredPosition;
            public Color textColor;
            public FontStyles textStyle;
        }
        private InventoryTabVisualState resourcesTabVisual;
        private InventoryTabVisualState documentsTabVisual;

        // Popups: Document Viewer, Confirm Dialog, Help Guide, Circuit Puzzle, Passcode
        private static readonly Dictionary<string, Sprite> documentSpriteCache = new Dictionary<string, Sprite>(StringComparer.OrdinalIgnoreCase);

        private GameObject documentViewerRoot;
        private TMP_Text docViewerTitleText;
        private GameObject docViewerFallbackCard;
        private Text docViewerBodyText;
        private Image docViewerImage;
        private TMP_Text docViewerHintText;
        private bool documentViewerReturnToInventory;

        public static void RegisterDocumentSprite(string docId, Sprite sprite)
        {
            if (string.IsNullOrEmpty(docId) || sprite == null) return;
            documentSpriteCache[docId] = sprite;
        }

        public static Sprite ResolveDocumentSprite(string docId)
        {
            if (string.IsNullOrEmpty(docId)) return null;
            if (documentSpriteCache.TryGetValue(docId, out Sprite cached) && cached != null)
                return cached;

            Sprite loaded = Resources.Load<Sprite>("Documents/" + docId);
            if (loaded == null)
            {
                Texture2D tex = Resources.Load<Texture2D>("Documents/" + docId);
                if (tex != null)
                {
                    loaded = Sprite.Create(tex, new Rect(0f, 0f, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f);
                }
            }

            if (loaded != null)
            {
                documentSpriteCache[docId] = loaded;
            }
            return loaded;
        }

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
        private GameObject sceneGameplayHudCanvas;
        // Game Over được thiết kế trực tiếp trong Scene; không dựng popup Game Over bằng code.
        private GameObject sceneGameOverCanvas;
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

        // Passcode Popup UI - bind trực tiếp Canvas MiniQuest1Canvas được thiết kế trong Scene.
        private GameObject passcodePopupRoot;
        private readonly TMP_Text[] passcodeDigitTexts = new TMP_Text[5];
        private TMP_Text passcodeStatusText;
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
            Transform sceneHud = FindSceneTransformByName("GameplayHUD_Canvas");
            sceneGameplayHudCanvas = sceneHud != null ? sceneHud.gameObject : null;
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
            // Đóng riêng trình xem tài liệu bằng ESC; không đóng nhầm các popup khác hoặc bật Pause Menu cùng frame.
            if (documentViewerRoot != null && documentViewerRoot.activeSelf &&
                Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame)
            {
                GameFlowManager.ConsumeEscapeThisFrame();
                CloseDocumentViewer();
            }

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
                // Giữ nguyên màu đỏ/gradient gốc của sprite, chỉ giảm độ sáng để nhấp nháy.
                float pulse = 0.55f + Mathf.Sin(Time.unscaledTime * 7f) * 0.45f;
                hpFillBar.color = new Color(pulse, pulse, pulse, 1f);
            }

            UpdateBatteryHUD();
            UpdateDetectionEyeHUD();
        }

        private void HandleHealthChanged(float currentHp, float maxHp)
        {
            if (hpFillBar == null || hpValueText == null) return;
            cachedHpRatio = maxHp > 0.01f ? Mathf.Clamp01(currentHp / maxHp) : 0f;
            hpFillBar.rectTransform.anchorMax = new Vector2(cachedHpRatio, 1f);
            SetComponentText(hpValueText, $"HP {Mathf.CeilToInt(currentHp)}/{Mathf.RoundToInt(maxHp)}");

            // HP luôn dùng màu gốc của sprite blood (không tint xanh/cam).
            // Hiệu ứng nhấp nháy khi HP <= 30% được xử lý trong Update().
            hpFillBar.color = Color.white;
        }

        private void HandleStaminaChanged(float currentStamina, float maxStamina)
        {
            if (staminaFillBar == null) return;
            float ratio = maxStamina > 0.01f ? Mathf.Clamp01(currentStamina / maxStamina) : 0f;
            staminaFillBar.rectTransform.anchorMax = new Vector2(ratio, 1f);

            // Stamina: xanh khi >60%, cam khi >30%, đỏ khi <=30%.
            if (ratio > 0.60f)
                staminaFillBar.color = new Color(0.13f, 0.77f, 0.37f, 1f); // #21C45E
            else if (ratio > 0.30f)
                staminaFillBar.color = new Color(0.96f, 0.62f, 0.04f, 1f); // #F59E0B
            else
                staminaFillBar.color = new Color(0.94f, 0.27f, 0.27f, 1f); // #EF4545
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

            // Bỏ thông báo "QUÁI ĐANG NGHI NGỜ" (alert == 1) để giữ yếu tố bất ngờ kinh dị; chỉ hiện khi thực sự bị phát hiện truy đuổi.
            if (alert <= 1)
            {
                detectionEyePanel.SetActive(false);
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
                SetComponentText(actionProgressLabel, label);
                if (actionProgressFill != null)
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
                }
            }
        }


        
        private void BindMainMenuSettingsButtons()
        {
            if (sceneMainMenuCanvas == null)
                sceneMainMenuCanvas = FindMainMenuCanvas();

            if (sceneMainMenuCanvas == null) return;

            // Gắn nút Tiếp tục (Btn_Continue) với Popup chọn 3 Khe Lưu JSON bền vững (Sprint 2.1)
            Transform continueButtonTransform =
                FindChildRecursive(sceneMainMenuCanvas.transform, "Btn_Continue");
            if (continueButtonTransform != null)
            {
                sceneContinueButtonObj = continueButtonTransform.gameObject;
                Button contBtn = sceneContinueButtonObj.GetComponent<Button>();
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
            if (sceneGameplayHudCanvas != null) sceneGameplayHudCanvas.SetActive(showGameplayHud);

            if (pauseMenuRoot != null)
            {
                bool showPause = state == GameFlowState.Paused;
                pauseMenuRoot.SetActive(showPause);
                if (showPause && firstPauseMenuButton != null && EventSystem.current != null)
                    EventSystem.current.SetSelectedGameObject(firstPauseMenuButton);
            }

            // Dùng GameOverCanvas được thiết kế thủ công trong Scene.
            bool showGameOver = state == GameFlowState.GameOver;
            if (sceneGameOverCanvas != null)
            {
                sceneGameOverCanvas.SetActive(showGameOver);
                if (showGameOver)
                    sceneGameOverCanvas.transform.SetAsLastSibling();
            }
            else if (gameOverRoot != null)
            {
                // Fallback an toàn nếu Scene chưa có GameOverCanvas.
                gameOverRoot.SetActive(showGameOver);
            }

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
                // Mỗi lần mở túi đồ, nếu có vật phẩm thì mặc định chọn ô đầu tiên.
                // Nếu túi trống, bỏ chọn để hiển thị trạng thái hướng dẫn.
                if (boundInventory != null && boundInventory.Items != null && boundInventory.Items.Count > 0)
                {
                    boundInventory.SetSelectedHotbarIndex(0);
                    selectedInventoryDetailIndex = 0;
                }
                else
                {
                    selectedInventoryDetailIndex = -1;
                }

                RefreshInventoryUI(boundInventory);
                SwitchInventoryTab(showDocuments: false);
                inventoryPopupRoot.SetActive(true);
                SetSceneHudForInventory(true);
                SetCursorAndPlayerLock(true);
                UpdateSceneInventoryDetail(selectedIdx: selectedInventoryDetailIndex);
                inventoryPopupRoot.transform.SetAsLastSibling();
                // Hotbar luôn nằm trên InventoryPanel để vẫn bấm chọn được khi túi đồ mở.
                if (sceneHotbarRoot != null) sceneHotbarRoot.SetAsLastSibling();
            }
            else
            {
                inventoryPopupRoot.SetActive(false);
                SetSceneHudForInventory(false);
                SetCursorAndPlayerLock(false);
            }
        }

        private void SetSceneHudForInventory(bool inventoryOpen)
        {
            if (sceneInventoryCanvas == null) return;
            if (inventoryOpen)
            {
                sceneHudObjectsHiddenForInventory.Clear();
                for (int i = 0; i < sceneInventoryCanvas.childCount; i++)
                {
                    Transform child = sceneInventoryCanvas.GetChild(i);
                    if (child == null || child == inventoryPopupRoot.transform || child == sceneHotbarRoot) continue;
                    if (child.gameObject.activeSelf)
                    {
                        sceneHudObjectsHiddenForInventory.Add(child.gameObject);
                        child.gameObject.SetActive(false);
                    }
                }
                if (sceneHotbarRoot != null) sceneHotbarRoot.gameObject.SetActive(true);
            }
            else
            {
                for (int i = 0; i < sceneHudObjectsHiddenForInventory.Count; i++)
                    if (sceneHudObjectsHiddenForInventory[i] != null) sceneHudObjectsHiddenForInventory[i].SetActive(true);
                sceneHudObjectsHiddenForInventory.Clear();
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
            OpenDocumentViewer(title, bodyContent, null, false);
        }

        public void OpenDocumentViewer(string title, string bodyContent, Sprite documentImage)
        {
            OpenDocumentViewer(title, bodyContent, documentImage, false);
        }

        public void OpenDocumentViewer(string title, string bodyContent, Sprite documentImage, bool returnToInventory)
        {
            if (documentViewerRoot == null) return;
            documentViewerReturnToInventory = returnToInventory;
            HideSubPopupsOnly();
            if (docViewerTitleText != null)
                docViewerTitleText.text = string.IsNullOrWhiteSpace(title) ? "TÀI LIỆU" : title.ToUpperInvariant();

            bool hasImage = documentImage != null;
            if (docViewerImage != null)
            {
                docViewerImage.sprite = documentImage;
                docViewerImage.preserveAspect = true;
                docViewerImage.gameObject.SetActive(hasImage);
            }
            if (docViewerFallbackCard != null)
            {
                docViewerFallbackCard.SetActive(!hasImage);
            }
            if (docViewerBodyText != null)
            {
                // Tài liệu có ảnh: chỉ hiển thị ảnh; nếu chưa có ảnh thì hiện thẻ giấy chữ dự phòng.
                docViewerBodyText.text = hasImage ? string.Empty : (bodyContent ?? string.Empty);
                docViewerBodyText.gameObject.SetActive(!hasImage);
            }
            if (docViewerHintText != null && string.IsNullOrWhiteSpace(docViewerHintText.text))
                docViewerHintText.text = "[TAB] XEM LẠI TÀI LIỆU TRONG HÀNH TRANG";

            documentViewerRoot.transform.SetAsLastSibling();
            documentViewerRoot.SetActive(true);
            AudioManager.Instance.PlayDocumentPageTurn();
            SetCursorAndPlayerLock(true);
        }

        private void CloseDocumentViewer()
        {
            if (documentViewerRoot != null) documentViewerRoot.SetActive(false);

            if (documentViewerReturnToInventory && inventoryPopupRoot != null)
            {
                inventoryPopupRoot.transform.SetAsLastSibling();
                inventoryPopupRoot.SetActive(true);
                SetSceneHudForInventory(true);
                SetCursorAndPlayerLock(true);
            }
            else
            {
                SetSceneHudForInventory(false);
                if (GameFlowManager.CurrentState == GameFlowState.Playing)
                    SetCursorAndPlayerLock(false);
            }
            documentViewerReturnToInventory = false;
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

            // Reuse the CircuitPuzzleUI attached to the scene-created MiniQuest2Root.
            // Only add one to that root as a fallback; never attach a second controller
            // to GameHUD_CanvasManager.
            if (circuitPuzzleUI == null)
            {
                Transform miniQuestCanvas = GameObject.Find("MiniQuest2Canvas")?.transform;
                Transform miniQuestRoot = miniQuestCanvas != null
                    ? miniQuestCanvas.Find("MiniQuest2Root")
                    : null;

                if (miniQuestRoot == null)
                {
                    Debug.LogError("[GameHUDManager] Không tìm thấy MiniQuest2Canvas/MiniQuest2Root.");
                    return;
                }

                circuitPuzzleUI = miniQuestRoot.GetComponent<CircuitPuzzleUI>();
                if (circuitPuzzleUI == null)
                    circuitPuzzleUI = miniQuestRoot.gameObject.AddComponent<CircuitPuzzleUI>();

                if (!circuitPuzzleUI.IsReady)
                    circuitPuzzleUI.Initialize();
            }

            if (circuitPuzzleUI == null || !circuitPuzzleUI.IsReady)
            {
                Debug.LogError("[GameHUDManager] Không thể mở MiniQuest 2: hãy kiểm tra cấu trúc MiniQuest2Canvas/MiniQuest2Root/PuzzlePanel và các object UI.");
                return;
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
            SetSceneHudForInventory(false);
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
            showingDocumentsTab = showDocuments;
            // Reuse the same Scene-built grid and detail panel for both tabs.
            // Keep ItemGridPanel active; only its data and click handlers change.
            if (itemsTabContainer != null) itemsTabContainer.SetActive(true);
            if (docsTabContainer != null && docsTabContainer != itemsTabContainer)
                docsTabContainer.SetActive(showDocuments);
            Transform resourcesTab = FindChildRecursive(inventoryPopupRoot != null ? inventoryPopupRoot.transform : null, "Tab_Resources");
            Transform documentsTab = FindChildRecursive(inventoryPopupRoot != null ? inventoryPopupRoot.transform : null, "Tab_Documents");
            // Hoán đổi trạng thái thiết kế của hai tab. Nội dung chữ (Tài nguyên/Tài liệu)
            // luôn gắn với đúng GameObject; chỉ đổi Sprite nền, kích thước, vị trí và màu chữ.
            SetInventoryTabVisual(resourcesTab, showDocuments ? documentsTabVisual : resourcesTabVisual);
            SetInventoryTabVisual(documentsTab, showDocuments ? resourcesTabVisual : documentsTabVisual);

            // Vị trí chính xác khi trang Tài liệu được chọn theo thông số người dùng cung cấp.
            if (showDocuments)
            {
                SetTabRect(resourcesTab, new Vector2(87f, -180.4f), new Vector2(299.1f, 119f));
                SetTabRect(documentsTab, new Vector2(383.2f, -207.1f), new Vector2(246.6f, 68.1f));
            }

            if (showDocuments)
            {
                selectedDocumentDetailIndex = boundInventory != null && boundInventory.Documents.Count > 0 ? 0 : -1;
                BindSceneSlotButtonsForDocuments();
                RefreshSceneDocumentsUI();
            }
            else
            {
                BindSceneSlotButtonsForItems();
                RefreshInventoryUI(boundInventory);
                UpdateSceneInventoryDetail(selectedIdx: selectedInventoryDetailIndex);
            }
        }

        private void SetInventoryTabVisual(Transform tab, InventoryTabVisualState state)
        {
            if (tab == null || state == null) return;

            Image bg = tab.GetComponent<Image>();
            if (bg != null)
            {
                bg.sprite = state.sprite;
                bg.color = state.imageColor;
            }

            RectTransform rect = tab.GetComponent<RectTransform>();
            if (rect != null)
            {
                rect.sizeDelta = state.sizeDelta;
                rect.anchoredPosition = state.anchoredPosition;
            }

            // Chỉ đổi màu chữ theo trạng thái; không đổi text, font, font size, style hay alignment.
            TMP_Text label = tab.GetComponentInChildren<TMP_Text>(true);
            if (label != null) label.color = state.textColor;
        }

        private void SetTabRect(Transform tab, Vector2 anchoredPosition, Vector2 sizeDelta)
        {
            if (tab == null) return;
            RectTransform rect = tab.GetComponent<RectTransform>();
            if (rect == null) return;
            rect.anchoredPosition = anchoredPosition;
            rect.sizeDelta = sizeDelta;
        }

        private InventoryTabVisualState CaptureInventoryTabVisual(Transform tab)
        {
            if (tab == null) return null;
            Image bg = tab.GetComponent<Image>();
            RectTransform rect = tab.GetComponent<RectTransform>();
            TMP_Text label = tab.GetComponentInChildren<TMP_Text>(true);
            return new InventoryTabVisualState
            {
                sprite = bg != null ? bg.sprite : null,
                imageColor = bg != null ? bg.color : Color.white,
                sizeDelta = rect != null ? rect.sizeDelta : Vector2.zero,
                anchoredPosition = rect != null ? rect.anchoredPosition : Vector2.zero,
                textColor = label != null ? label.color : Color.white,
                textStyle = label != null ? label.fontStyle : FontStyles.Normal
            };
        }


        public void RefreshInventoryUI(InventoryManager inv)
        {
            if (inv != null) boundInventory = inv;

            int totalCount = boundInventory != null ? boundInventory.TotalItemCount : 0;
            if (bagBadgeText != null)
            {
                SetComponentText(bagBadgeText, totalCount.ToString());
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

                    Sprite itemSprite = GetHotbarIcon(entry.itemId, entry.category);

                    if (hotbarSlotIcons[i] != null)
                    {
                        hotbarSlotIcons[i].sprite = itemSprite;
                        hotbarSlotIcons[i].preserveAspect = true;
                        hotbarSlotIcons[i].raycastTarget = false;
                        hotbarSlotIcons[i].gameObject.SetActive(itemSprite != null);
                    }

                    // Có PNG thì ưu tiên icon gốc; không có PNG thì hiện chữ viết tắt.
                    if (hotbarFallbackLabels[i] != null)
                    {
                        hotbarFallbackLabels[i].text = itemSprite == null
                            ? GetItemAbbreviation(entry.category)
                            : string.Empty;
                        hotbarFallbackLabels[i].gameObject.SetActive(itemSprite == null);
                    }
                }
                else
                {
                    hotbarSlotItemIds[i] = string.Empty;
                    SetHotbarText(i, string.Empty);

                    if (hotbarSlotIcons[i] != null)
                        hotbarSlotIcons[i].gameObject.SetActive(false);

                    if (hotbarFallbackLabels[i] != null)
                    {
                        hotbarFallbackLabels[i].text = string.Empty;
                        hotbarFallbackLabels[i].gameObject.SetActive(false);
                    }
                }
            }

            // Scene-built Inventory: cập nhật icon, số lượng và viền chọn cho 9 ô.
            for (int i = 0; i < sceneInventorySlots.Count; i++)
            {
                bool hasItem = entries != null && i < count && entries[i].count > 0;
                if (sceneInventorySlots[i] != null) sceneInventorySlots[i].SetActive(hasItem);
                if (hasItem)
                {
                    InventoryEntry entry = entries[i];
                    if (i < sceneInventorySlotIcons.Count && sceneInventorySlotIcons[i] != null)
                    {
                        sceneInventorySlotIcons[i].sprite = GetHotbarIcon(entry.itemId, entry.category);
                        sceneInventorySlotIcons[i].preserveAspect = true;
                        sceneInventorySlotIcons[i].gameObject.SetActive(sceneInventorySlotIcons[i].sprite != null);
                    }
                    if (i < sceneInventorySlotCounts.Count && sceneInventorySlotCounts[i] != null)
                        SetComponentText(sceneInventorySlotCounts[i], entry.count.ToString("00"));
                }
                bool selected = i == selectedIdx;
                if (i < sceneInventorySelectionBorders.Count && sceneInventorySelectionBorders[i] != null)
                    sceneInventorySelectionBorders[i].gameObject.SetActive(selected);
            }
            if (!showingDocumentsTab)
                UpdateSceneInventoryDetail(selectedIdx: selectedInventoryDetailIndex);
            else
                RefreshSceneDocumentsUI();

            // 2. Cập nhật Popup Túi Đồ mở rộng [Tab] (fallback cũ nếu Scene không có panel mới).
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
            selectedDocumentDetailIndex = docIndex;
            RefreshSceneDocumentsUI();
        }

        private void OpenSelectedDocumentPreview()
        {
            if (!showingDocumentsTab || boundInventory == null) return;
            if (selectedDocumentDetailIndex < 0 || selectedDocumentDetailIndex >= boundInventory.Documents.Count) return;
            CollectedDocument doc = boundInventory.Documents[selectedDocumentDetailIndex];
            Sprite preview = doc.previewImage != null ? doc.previewImage : ResolveDocumentSprite(doc.documentId);
            OpenDocumentViewer(doc.title, doc.content, preview, true);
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
                SetComponentColor(objectiveText, new Color(0.92f, 0.96f, 1f, 1f));
                if (!string.Equals(lastObjectiveValue, newObjective, StringComparison.Ordinal))
                {
                    lastObjectiveValue = newObjective;
                    SetComponentText(objectiveText, newObjective);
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
            SetComponentColor(objectiveText, new Color(0.42f, 0.96f, 0.58f, 1f));
            SetComponentText(objectiveText, completedText);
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
                SetComponentText(promptText, prompt);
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
                SetComponentText(notificationText, message);
            }
        }

        public void SetWeaponHUD(bool visible, string statusText)
        {
            if (weaponPanel == null) return;

            statusText = statusText ?? string.Empty;
            // Xuống dòng trước phần hướng dẫn thao tác
            statusText = statusText.Replace(" ([Chuột", "\n([Chuột");

            if (weaponPanel.activeSelf != visible) weaponPanel.SetActive(visible);

            if (visible && !string.Equals(lastWeaponValue, statusText, StringComparison.Ordinal))
            {
                lastWeaponValue = statusText;
                SetComponentText(weaponText, statusText);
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
            if (passcodePopupRoot == null)
            {
                Debug.LogError("[GameHUDManager] Không tìm thấy MiniQuest1Root. Hãy kiểm tra MiniQuest1Canvas trong Scene.", this);
                return;
            }

            onDigitClicked = digitCallback;
            onClearClicked = clearCallback;
            onSubmitClicked = submitCallback;
            onCloseClicked = closeCallback;

            UpdatePasscodeDisplay(string.Empty, "NHẬP MẬT MÃ 5 CHỮ SỐ", new Color(0.80f, 0.95f, 1f, 1f));
            passcodePopupRoot.transform.SetAsLastSibling();
            passcodePopupRoot.SetActive(true);
        }

        public void UpdatePasscodeDisplay(string currentCode, string statusMsg, Color statusColor)
        {
            if (passcodePopupRoot == null) return;

            string code = currentCode ?? string.Empty;
            for (int i = 0; i < passcodeDigitTexts.Length; i++)
            {
                TMP_Text digitText = passcodeDigitTexts[i];
                if (digitText == null) continue;

                digitText.text = i < code.Length ? code[i].ToString() : "_";
            }

            if (passcodeStatusText != null)
            {
                // Nếu mã dài hơn 5 chữ số (VD: CĐ5 Phòng Giám Đốc 070300) hiển thị thêm chuỗi đang nhập để người chơi thấy đủ 6 số
                string finalStatus = statusMsg ?? string.Empty;
                if (code.Length > passcodeDigitTexts.Length)
                {
                    finalStatus = string.IsNullOrEmpty(finalStatus) ? $"[{code}]" : $"{finalStatus}  [{code}]";
                }
                passcodeStatusText.text = finalStatus;
                passcodeStatusText.color = statusColor;
            }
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

            // 2. Tâm ngắm: dùng PNG Crosshair đã thiết kế trong GameplayHUD_Canvas.
            // Không tạo thêm Crosshair bằng code để tránh hai tâm ngắm chồng lên nhau.

            // Các thành phần HUD đã được thiết kế trong GameplayHUD_Canvas:
            // chỉ bind tham chiếu, không tạo lại panel/text/ảnh bằng code.
            BindSceneGameplayHudElements();
            BindSceneCrosshair();
            BuildHealthAndStaminaHUD();

            // 6. Giữa phía dưới: Thanh Hành Trang 9 ô [1-9] (GDD Bảng 5.1)
            BuildBottomHotbarHUD();

            // 7. Góc dưới phải: Ô Năng Lực DNA [X] + Thông tin Vũ khí + Pin Đèn pin
            BuildAbilityAndWeaponHUD();
            BuildBatteryHUD();

            // Objective và Inventory HUD dùng giao diện dựng sẵn trong Scene.
            BindSceneObjectiveHud();
            BindSceneInventoryHud();

            // 10. Popups trong game
            BuildClawSlashOverlay();
            BindSceneInventoryPanel();
            // Bind trước khi gom HUD để GameOverCanvas không bị đưa vào GameplayHUD_Root.
            BindSceneGameOverCanvas();
            BindSceneDocumentViewer();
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
            if (sceneGameOverCanvas == null)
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
                if (sceneGameOverCanvas != null && child.gameObject == sceneGameOverCanvas) continue;
                if (child.GetComponent<EventSystem>() != null) continue;
                child.SetParent(gameplayHudRoot.transform, false);
            }

            gameplayHudRoot.SetActive(false);
        }

        private void BindSceneGameplayHudElements()
        {
            Transform root = FindSceneTransformByName("GameplayHUD_Canvas");
            if (root == null)
            {
                Debug.LogError("[GameHUDManager] Không tìm thấy GameplayHUD_Canvas.", this);
                return;
            }

            // Interaction prompt
            Transform prompt = FindChildRecursive(root, "InteractionPrompt");
            if (prompt != null)
            {
                promptPanel = prompt.gameObject;
                promptText = FindFirstLegacyText(prompt);
                promptPanel.SetActive(false);
            }

            // Notification
            Transform notification = FindChildRecursive(root, "TopCenter_Notification");
            if (notification != null)
            {
                notificationPanel = notification.gameObject;
                notificationText = FindFirstLegacyText(notification);
                notificationPanel.SetActive(false);
            }

            // Action progress
            Transform progress = FindChildRecursive(root, "ActionProgress");
            if (progress != null)
            {
                actionProgressPanel = progress.gameObject;
                actionProgressLabel = FindFirstLegacyText(progress);
                Transform fill = FindFirstImageNamed(progress, "Fill", "ProgressFill", "ActionProgressFill");
                if (fill != null) actionProgressFill = fill.GetComponent<Image>();
                actionProgressPanel.SetActive(false);
            }

            // Eye/detection indicator is not shown as a separate designed object in the current hierarchy.
            // Keep it code-generated only if no matching scene object exists.
            Transform eye = FindChildRecursive(root, "DetectionEyeHUD");
            if (eye != null)
            {
                detectionEyePanel = eye.gameObject;
                detectionEyeBg = eye.GetComponent<Image>();
                detectionEyeText = FindTextComponent(eye) as Text;
                detectionEyePanel.SetActive(false);
            }
            else
            {
                // Detection Eye chưa có object thiết kế trong Scene nên giữ fallback code cho tính năng cảnh báo.
                detectionEyePanel = CreatePanel("DetectionEyeHUD", transform, new Vector2(0.5f, 0.5f),
                    new Vector2(0f, 52f), new Vector2(360f, 34f),
                    new Color(0.08f, 0.1f, 0.14f, 0.78f));
                detectionEyeBg = detectionEyePanel.GetComponent<Image>();
                detectionEyeBg.raycastTarget = false;
                detectionEyeText = CreateText("EyeText", detectionEyePanel.transform,
                    string.Empty, 16, Color.white, TextAnchor.MiddleCenter);
                detectionEyePanel.SetActive(false);
            }
        }

        private void BindSceneObjectiveHud()
        {
            Transform root = FindSceneTransformByName("TopLeft_Objective");
            if (root == null)
            {
                Debug.LogWarning("[GameHUDManager] Không tìm thấy TopLeft_Objective; Objective HUD không được bind.", this);
                return;
            }

            objectivePanel = root.gameObject;
            Transform description = FindChildRecursive(root, "Text_Description");
            objectiveText = FindFirstLegacyText(description != null ? description : root);
            objectivePanel.SetActive(false);
        }

        private void BindSceneInventoryHud()
        {
            Transform root = FindSceneTransformByName("BottomLeft_Inventory");
            if (root == null)
            {
                Debug.LogWarning("[GameHUDManager] Không tìm thấy BottomLeft_Inventory; Inventory HUD không được bind.", this);
                return;
            }

            Transform icon = FindChildRecursive(root, "InventoryIcon");
            // Text_Inventory là nhãn thiết kế sẵn, không dùng làm bộ đếm số lượng.
            // Bộ đếm chỉ được cập nhật nếu Scene có BagCountBadge riêng.
            Transform badge = FindChildRecursive(root, "BagCountBadge");
            bagBadgeText = badge != null ? FindFirstLegacyText(badge) : null;

            // Nút bấm được gắn vào root đã thiết kế; không tạo thêm nút/hình/text.
            Button button = root.GetComponent<Button>();
            if (button == null) button = root.gameObject.AddComponent<Button>();
            button.onClick.RemoveListener(ToggleInventoryPopup);
            button.onClick.AddListener(ToggleInventoryPopup);

            Graphic target = icon != null ? icon.GetComponent<Graphic>() : root.GetComponent<Graphic>();
            if (target != null) button.targetGraphic = target;
            if (target != null) target.raycastTarget = true;

            if (bagBadgeText != null) SetComponentText(bagBadgeText, "0");
        }

        private Component FindFirstLegacyText(Transform root)
        {
            return FindTextComponent(root);
        }

        private Transform FindFirstImageNamed(Transform root, params string[] nameHints)
        {
            if (root == null) return null;
            Transform[] children = root.GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < children.Length; i++)
            {
                string n = children[i].name;
                for (int j = 0; j < nameHints.Length; j++)
                    if (n.IndexOf(nameHints[j], StringComparison.OrdinalIgnoreCase) >= 0 &&
                        children[i].GetComponent<Image>() != null)
                        return children[i];
            }
            return null;
        }

        private void BindSceneCrosshair()
        {
            // Tìm Crosshair bên trong GameplayHUD_Canvas để dùng đúng PNG do người dùng thiết kế.
            Transform gameplayCanvas = FindSceneTransformByName("GameplayHUD_Canvas");
            if (gameplayCanvas == null)
            {
                Debug.LogError("[GameHUDManager] Không tìm thấy GameplayHUD_Canvas để bind Crosshair.", this);
                return;
            }

            Transform crosshairTransform = FindChildRecursive(gameplayCanvas, "Crosshair");
            if (crosshairTransform == null)
            {
                Debug.LogError("[GameHUDManager] Không tìm thấy Crosshair bên trong GameplayHUD_Canvas.", gameplayCanvas);
                return;
            }

            sceneCrosshairImage = crosshairTransform.GetComponent<Image>();
            if (sceneCrosshairImage == null)
            {
                Debug.LogError("[GameHUDManager] Crosshair cần có component UI Image và Source Image là PNG Ngắm.", crosshairTransform);
                return;
            }

            // Giữ nguyên vị trí/kích thước đã chỉnh trong Inspector; chỉ bảo đảm luôn hiển thị
            // và không chặn thao tác tương tác với UI khác.
            sceneCrosshairImage.color = Color.white;
            sceneCrosshairImage.raycastTarget = false;
            sceneCrosshairImage.enabled = true;
            if (!crosshairTransform.gameObject.activeSelf)
                crosshairTransform.gameObject.SetActive(true);
        }

        private void BuildHealthAndStaminaHUD()
        {
            // Dùng UI đã thiết kế trong GameplayHUD_Canvas; tuyệt đối không tạo thêm
            // HealthStaminaHUD bằng code để tránh xuất hiện hai bộ thanh HP/Stamina.
            Transform gameplayCanvas = FindSceneTransformByName("GameplayHUD_Canvas");

            if (gameplayCanvas == null)
            {
                Debug.LogError("[GameHUDManager] Không tìm thấy GameplayHUD_Canvas trong Scene.", this);
                return;
            }

            Transform hudRoot = FindChildRecursive(gameplayCanvas, "HealthStaminaHUD");
            if (hudRoot == null)
            {
                Debug.LogError("[GameHUDManager] Không tìm thấy HealthStaminaHUD bên trong GameplayHUD_Canvas.", this);
                return;
            }

            // HPGroup: HPText + HPBar/HPFill
            Transform hpGroup = FindChildRecursive(hudRoot, "HPGroup");
            Transform hpTextTransform = hpGroup != null
                ? FindChildRecursive(hpGroup, "HPText")
                : null;
            Transform hpBar = hpGroup != null
                ? FindChildRecursive(hpGroup, "HPBar")
                : null;
            Transform hpFillTransform = hpBar != null
                ? FindChildRecursive(hpBar, "HPFill")
                : null;

            hpValueText = FindTextComponent(hpTextTransform);
            hpFillBar = hpFillTransform != null
                ? hpFillTransform.GetComponent<Image>()
                : null;

            // StaminaGroup: StaminaText + StaminaBar/StaminaFill
            Transform staminaGroup = FindChildRecursive(hudRoot, "StaminaGroup");
            Transform staminaBar = staminaGroup != null
                ? FindChildRecursive(staminaGroup, "StaminaBar")
                : null;
            Transform staminaFillTransform = staminaBar != null
                ? FindChildRecursive(staminaBar, "StaminaFill")
                : null;

            staminaFillBar = staminaFillTransform != null
                ? staminaFillTransform.GetComponent<Image>()
                : null;

            if (hpFillBar == null || hpValueText == null || staminaFillBar == null)
            {
                Debug.LogError(
                    "[GameHUDManager] Bind HP/Stamina chưa đủ. Kiểm tra đúng tên và cấu trúc: " +
                    "HealthStaminaHUD/HPGroup/HPText, HPBar/HPFill, " +
                    "StaminaGroup/StaminaBar/StaminaFill.",
                    hudRoot);
                return;
            }

            // Image dùng Simple + anchor co giãn để giữ nguyên sprite/gradient,
            // không dùng Image.Type.Filled vì Filled có thể cắt phần gradient ở mép phải.
            hpFillBar.type = Image.Type.Simple;
            hpFillBar.raycastTarget = false;
            staminaFillBar.type = Image.Type.Simple;
            staminaFillBar.raycastTarget = false;

            // Đảm bảo thanh đầy ở trạng thái khởi tạo; các event sẽ cập nhật ratio thực tế.
            hpFillBar.rectTransform.anchorMin = Vector2.zero;
            hpFillBar.rectTransform.anchorMax = Vector2.one;
            hpFillBar.rectTransform.offsetMin = Vector2.zero;
            hpFillBar.rectTransform.offsetMax = Vector2.zero;

            staminaFillBar.rectTransform.anchorMin = Vector2.zero;
            staminaFillBar.rectTransform.anchorMax = Vector2.one;
            staminaFillBar.rectTransform.offsetMin = Vector2.zero;
            staminaFillBar.rectTransform.offsetMax = Vector2.zero;
        }

        private void BuildBottomHotbarHUD()
        {
            // Không tạo Hotbar mới bằng code nữa. Chỉ dùng 9 ô được thiết kế trong Scene.
            HideLegacyCodeHotbar();

            if (TryBindSceneHotbar())
            {
                usingSceneHotbar = true;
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
            for (int i = 0; i < allTransforms.Length; i++)
            {
                Transform candidate = allTransforms[i];
                if (candidate == null || !candidate.gameObject.scene.IsValid())
                    continue;

                if (candidate.name.Equals("BottomHotbar9", StringComparison.OrdinalIgnoreCase))
                {
                    candidate.gameObject.SetActive(false);
                }
            }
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
                button.onClick.AddListener(() => SelectHotbarSlot(slotIndex));

                hotbarSlotBgs[i].raycastTarget = true;

                if (hotbarSlotIcons[i] != null)
                {
                    hotbarSlotIcons[i].raycastTarget = false;
                    hotbarSlotIcons[i].gameObject.SetActive(false);
                }

                SetComponentText(hotbarSlotTexts[i], string.Empty);
                Graphic textGraphic = hotbarSlotTexts[i] as Graphic;
                if (textGraphic != null) textGraphic.raycastTarget = false;

                // Tạo nhãn fallback riêng, không dùng chung CountText để số lượng
                // vẫn giữ nguyên vị trí ở góc dưới bên phải của slot.
                hotbarFallbackLabels[i] = CreateHotbarFallbackLabel(slot, countTransform);

                hotbarSlotItemIds[i] = string.Empty;
            }

            return true;
        }

        private Text CreateHotbarFallbackLabel(Transform slot, Transform countTransform)
        {
            if (slot == null) return null;

            Transform existing = FindChildRecursive(slot, "ItemFallbackLabel");
            Text label = existing != null ? existing.GetComponent<Text>() : null;

            if (label == null)
            {
                GameObject labelObject = new GameObject(
                    "ItemFallbackLabel",
                    typeof(RectTransform),
                    typeof(CanvasRenderer),
                    typeof(Text));
                labelObject.transform.SetParent(slot, false);
                label = labelObject.GetComponent<Text>();
            }

            RectTransform rect = label.rectTransform;
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = new Vector2(3f, 5f);
            rect.offsetMax = new Vector2(-3f, -5f);
            rect.localScale = Vector3.one;

            label.font = defaultFont;
            label.fontSize = 15;
            label.fontStyle = FontStyle.Bold;
            label.alignment = TextAnchor.MiddleCenter;
            label.horizontalOverflow = HorizontalWrapMode.Overflow;
            label.verticalOverflow = VerticalWrapMode.Truncate;
            label.color = Color.white;
            label.raycastTarget = false;
            label.supportRichText = false;

            // Đặt nhãn trước CountText nếu CountText là con trực tiếp của slot,
            // để số lượng luôn được vẽ phía trên và không bị che khuất.
            label.transform.SetAsLastSibling();
            if (countTransform != null && countTransform.parent == slot)
                countTransform.SetAsLastSibling();

            label.text = string.Empty;
            label.gameObject.SetActive(false);
            return label;
        }

        private string GetItemAbbreviation(ItemCategory category)
        {
            switch (category)
            {
                case ItemCategory.Medkit: return "MED";
                case ItemCategory.Bandage: return "BAN";
                case ItemCategory.Knife: return "KNF";
                case ItemCategory.Keycard: return "KEY";
                case ItemCategory.Fuse: return "FUS";
                case ItemCategory.SampleVial: return "SMP";
                case ItemCategory.Chemical: return "CHE";
                case ItemCategory.Tool: return "TOL";
                case ItemCategory.Handgun: return "GUN";
                case ItemCategory.Flashlight: return "FL";
                case ItemCategory.Wire: return "WIR";
                case ItemCategory.USB: return "USB";
                case ItemCategory.Battery: return "BAT";
                case ItemCategory.Ammo: return "AMM";
                default: return "?";
            }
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

        private void SetComponentColor(Component component, Color color)
        {
            if (component == null) return;
            PropertyInfo colorProperty = component.GetType().GetProperty(
                "color", BindingFlags.Instance | BindingFlags.Public);
            if (colorProperty != null && colorProperty.CanWrite &&
                colorProperty.PropertyType == typeof(Color))
                colorProperty.SetValue(component, color, null);
        }

        private Sprite GetHotbarIcon(string itemId, ItemCategory category)
        {
            if (hotbarIconMappings == null) return null;

            // Ưu tiên 1: tìm icon riêng theo Item ID (ví dụ prop_chair, prop_iv_stand).
            if (!string.IsNullOrWhiteSpace(itemId))
            {
                for (int i = 0; i < hotbarIconMappings.Length; i++)
                {
                    HotbarIconMapping mapping = hotbarIconMappings[i];
                    if (mapping != null &&
                        !string.IsNullOrWhiteSpace(mapping.itemId) &&
                        string.Equals(mapping.itemId.Trim(), itemId.Trim(), StringComparison.OrdinalIgnoreCase) &&
                        mapping.sprite != null)
                    {
                        return mapping.sprite;
                    }
                }
            }

            // Ưu tiên 2: nếu chưa có mapping riêng, dùng icon chung theo Category
            // để các vật phẩm tiêu hao cũ vẫn hiển thị như trước.
            for (int i = 0; i < hotbarIconMappings.Length; i++)
            {
                HotbarIconMapping mapping = hotbarIconMappings[i];
                if (mapping != null &&
                    string.IsNullOrWhiteSpace(mapping.itemId) &&
                    mapping.category == category &&
                    mapping.sprite != null)
                {
                    return mapping.sprite;
                }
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

        private void BindSceneWeaponHUD()
        {
            Transform panel = FindSceneTransformByName("WeaponHUDPanel");
            if (panel == null)
            {
                Debug.LogError("[GameHUDManager] Không tìm thấy WeaponHUDPanel trong GameplayHUD_Canvas.", this);
                weaponPanel = null;
                weaponText = null;
                return;
            }

            Transform textTransform = FindChildRecursive(panel, "WeaponText");
            if (textTransform == null)
            {
                Debug.LogError("[GameHUDManager] Không tìm thấy WeaponText bên trong WeaponHUDPanel.", panel);
                weaponPanel = panel.gameObject;
                weaponText = null;
                return;
            }

            weaponPanel = panel.gameObject;
            weaponText = FindTextComponent(textTransform);

            if (weaponText == null)
                Debug.LogError("[GameHUDManager] WeaponText cần có TextMeshProUGUI hoặc UI Text.", textTransform);
            else
                SetComponentText(weaponText, string.Empty);

            // Trạng thái hiển thị được điều khiển bởi SetWeaponHUD() như logic cũ.
            weaponPanel.SetActive(false);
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

            // Weapon HUD đã được desen trong GameplayHUD_Canvas.
            // Chỉ bind tham chiếu, không tạo Panel/Text trùng bằng code.
            BindSceneWeaponHUD();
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
                // Thanh còn pin giữ nguyên màu đã thiết kế trong Inspector (ví dụ xanh cyan).
                // Chỉ các thanh hết pin mới chuyển sang màu tối để phân biệt.
                Color emptyColor = new Color(0.22f, 0.26f, 0.31f, 1f);

                for (int i = 0; i < 4; i++)
                {
                    if (batteryBars[i] != null)
                        batteryBars[i].color = i < activeBars ? batteryBarOriginalColors[i] : emptyColor;
                }
            }

            int reserveCount = boundBattery.ReserveBatteryCount;
            if (batteryReserveText != null && reserveCount != lastReserveBatteryCount)
            {
                lastReserveBatteryCount = reserveCount;
                SetComponentText(batteryReserveText, "x" + reserveCount);
            }
        }

        private void BuildBatteryHUD()
        {
            Transform root = FindSceneTransformByName("BottomLeft_Battery");
            if (root == null)
            {
                Debug.LogError("[GameHUDManager] Không tìm thấy BottomLeft_Battery trong GameplayHUD_Canvas.", this);
                return;
            }

            batteryPanel = root.gameObject;
            batteryPanel.SetActive(false);

            Transform reserve = FindChildRecursive(root, "Text_BatteryReserve");
            batteryReserveText = reserve != null ? FindTextComponent(reserve) : null;

            for (int i = 0; i < batteryBars.Length; i++)
            {
                Transform bar = FindChildRecursive(root, $"BatteryBar_{i + 1:00}");
                batteryBars[i] = bar != null ? bar.GetComponent<Image>() : null;
                if (batteryBars[i] == null)
                    Debug.LogError($"[GameHUDManager] Thiếu Image BatteryBar_{i + 1:00}.", root);
                else
                {
                    batteryBars[i].raycastTarget = false;
                    batteryBarOriginalColors[i] = batteryBars[i].color;
                }
            }

            if (batteryReserveText == null)
                Debug.LogError("[GameHUDManager] Không tìm thấy Text_BatteryReserve (Legacy Text).", root);

            lastBatteryBarCount = -1;
            lastReserveBatteryCount = -1;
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

        private void BindSceneInventoryPanel()
        {
            Transform canvas = FindSceneTransformByName("GameplayHUD_Canvas");
            Transform panel = FindSceneTransformByName("InventoryPanel");
            if (canvas == null || panel == null)
            {
                Debug.LogError("[GameHUDManager] Không tìm thấy GameplayHUD_Canvas hoặc InventoryPanel trong Scene. Hãy kiểm tra tên object.", this);
                return;
            }

            sceneInventoryCanvas = canvas;
            sceneHotbarRoot = FindChildRecursive(canvas, "HotbarRoot");
            inventoryPopupRoot = panel.gameObject;
            inventoryPopupRoot.SetActive(false);

            Transform resourcesTab = FindChildRecursive(panel, "Tab_Resources");
            Transform documentsTab = FindChildRecursive(panel, "Tab_Documents");
            // Trong Scene, trạng thái mặc định được thiết kế là Tài nguyên đang chọn.
            // Snapshot hai nút để khi đổi tab chỉ hoán đổi sprite/kích thước/màu đã có.
            resourcesTabVisual = CaptureInventoryTabVisual(resourcesTab);
            documentsTabVisual = CaptureInventoryTabVisual(documentsTab);
            Transform grid = FindChildRecursive(panel, "ItemGrid");
            Transform gridPanel = FindChildRecursive(panel, "ItemGridPanel");
            itemsTabContainer = gridPanel != null ? gridPanel.gameObject : (grid != null ? grid.gameObject : null);
            Transform existingDocs = FindChildRecursive(panel, "DocumentsGrid");
            if (existingDocs == null) existingDocs = FindChildRecursive(panel, "DocumentGrid");
            if (existingDocs == null) existingDocs = FindChildRecursive(panel, "DocumentsPanel");
            docsTabContainer = existingDocs != null ? existingDocs.gameObject : null;
            if (docsTabContainer != null) docsTabContainer.SetActive(false);

            if (resourcesTab != null)
            {
                Image bg = resourcesTab.GetComponent<Image>();
                if (bg != null) tabItemsBtnBg = bg;
                Button b = resourcesTab.GetComponent<Button>();
                if (b == null) b = resourcesTab.gameObject.AddComponent<Button>();
                b.onClick.RemoveAllListeners();
                b.onClick.AddListener(() => SwitchInventoryTab(false));
            }
            if (documentsTab != null)
            {
                Image bg = documentsTab.GetComponent<Image>();
                if (bg != null) tabDocsBtnBg = bg;
                Button b = documentsTab.GetComponent<Button>();
                if (b == null) b = documentsTab.gameObject.AddComponent<Button>();
                b.onClick.RemoveAllListeners();
                b.onClick.AddListener(() => SwitchInventoryTab(true));
            }

            sceneInventorySlots.Clear(); sceneInventorySlotIcons.Clear();
            sceneInventorySlotCounts.Clear(); sceneInventorySelectionBorders.Clear();
            sceneInventorySlotButtons.Clear();
            for (int i = 0; i < 9; i++)
            {
                Transform slot = FindChildRecursive(grid, $"ItemSlot_{i + 1:00}");
                if (slot == null) continue;
                sceneInventorySlots.Add(slot.gameObject);
                Transform icon = FindChildRecursive(slot, "ItemIcon");
                Transform count = FindChildRecursive(slot, "ItemCount");
                Transform border = FindChildRecursive(slot, "SelectionBorder");
                sceneInventorySlotIcons.Add(icon != null ? icon.GetComponent<Image>() : null);
                sceneInventorySlotCounts.Add(FindTextComponent(count));
                sceneInventorySelectionBorders.Add(border != null ? border.GetComponent<Image>() : null);
                Button slotButton = slot.GetComponent<Button>();
                if (slotButton == null) slotButton = slot.gameObject.AddComponent<Button>();
                sceneInventorySlotButtons.Add(slotButton);
                int index = i;
                slotButton.onClick.RemoveAllListeners();
                slotButton.onClick.AddListener(() => SelectHotbarSlot(index));
                if (sceneInventorySlotCounts[i] != null) SetComponentText(sceneInventorySlotCounts[i], string.Empty);
                if (sceneInventorySlotIcons[i] != null) sceneInventorySlotIcons[i].gameObject.SetActive(false);
                if (sceneInventorySelectionBorders[i] != null) sceneInventorySelectionBorders[i].gameObject.SetActive(false);
            }

            Transform detail = FindChildRecursive(panel, "ItemDetailPanel");
            if (detail != null)
            {
                sceneItemNameText = FindTextComponent(FindChildRecursive(detail, "ItemName"));
                sceneItemQuantityText = FindTextComponent(FindChildRecursive(detail, "ItemQuantity"));
                sceneItemDescriptionText = FindTextComponent(FindChildRecursive(detail, "ItemDescription"));
                // Mô tả / nội dung tài liệu dài nằm trong khung cuộn ItemDescriptionScroll để không tràn xuống Hotbar.
                sceneItemDescriptionScroll = sceneItemDescriptionText != null ? sceneItemDescriptionText.GetComponentInParent<ScrollRect>(true) : null;
                // Không can thiệp vào thiết lập hiển thị tên tài liệu.
                // Giữ nguyên wrapping, overflow, font size và alignment đã cấu hình trong Scene.
                TMP_Text descriptionLabel = sceneItemDescriptionText as TMP_Text;
                if (descriptionLabel != null)
                {
                    descriptionLabel.enableWordWrapping = true;
                    descriptionLabel.overflowMode = TextOverflowModes.Overflow;
                }
                Transform preview = FindChildRecursive(detail, "ItemPreviewImage");
                sceneItemPreviewImage = preview != null ? preview.GetComponent<Image>() : null;
                if (sceneItemPreviewImage != null)
                {
                    Button previewButton = sceneItemPreviewImage.GetComponent<Button>();
                    if (previewButton == null) previewButton = sceneItemPreviewImage.gameObject.AddComponent<Button>();
                    previewButton.onClick.RemoveAllListeners();
                    previewButton.onClick.AddListener(OpenSelectedDocumentPreview);
                }
            }

            Transform close = FindChildRecursive(panel, "InventoryBackButton");
            if (close != null)
            {
                Button closeButton = close.GetComponent<Button>();
                if (closeButton == null) closeButton = close.gameObject.AddComponent<Button>();
                closeButton.onClick.RemoveAllListeners();
                closeButton.onClick.AddListener(ToggleInventoryPopup);
            }

            Transform bag = FindSceneTransformByName("BottomLeft_Inventory");
            if (bag != null)
            {
                Button bagButton = bag.GetComponent<Button>();
                if (bagButton == null) bagButton = bag.gameObject.AddComponent<Button>();
                bagButton.onClick.RemoveListener(ToggleInventoryPopup);
                bagButton.onClick.AddListener(ToggleInventoryPopup);
            }
        }

        private void BindSceneSlotButtonsForItems()
        {
            for (int i = 0; i < sceneInventorySlotButtons.Count; i++)
            {
                Button b = sceneInventorySlotButtons[i];
                if (b == null) continue;
                int index = i;
                b.onClick.RemoveAllListeners();
                b.onClick.AddListener(() => SelectHotbarSlot(index));
            }
        }

        private void BindSceneSlotButtonsForDocuments()
        {
            for (int i = 0; i < sceneInventorySlotButtons.Count; i++)
            {
                Button b = sceneInventorySlotButtons[i];
                if (b == null) continue;
                int index = i;
                b.onClick.RemoveAllListeners();
                b.onClick.AddListener(() => SelectDocumentSlot(index));
            }
        }

        private void SelectDocumentSlot(int index)
        {
            if (boundInventory == null || index < 0 || index >= boundInventory.Documents.Count) return;
            selectedDocumentDetailIndex = index;
            RefreshSceneDocumentsUI();
        }

        private void RefreshSceneDocumentsUI()
        {
            if (!showingDocumentsTab || boundInventory == null) return;
            IReadOnlyList<CollectedDocument> docs = boundInventory.Documents;
            int visibleCount = Mathf.Min(sceneInventorySlots.Count, docs.Count);
            for (int i = 0; i < sceneInventorySlots.Count; i++)
            {
                bool hasDoc = i < visibleCount;
                if (sceneInventorySlots[i] != null) sceneInventorySlots[i].SetActive(hasDoc);
                if (i < sceneInventorySlotIcons.Count && sceneInventorySlotIcons[i] != null)
                {
                    Image icon = sceneInventorySlotIcons[i];
                    Sprite sprite = hasDoc
                        ? (docs[i].previewImage != null ? docs[i].previewImage : ResolveDocumentSprite(docs[i].documentId))
                        : null;
                    icon.sprite = sprite;
                    icon.preserveAspect = true;
                    icon.gameObject.SetActive(hasDoc && sprite != null);
                }
                if (i < sceneInventorySlotCounts.Count && sceneInventorySlotCounts[i] != null)
                {
                    SetComponentText(sceneInventorySlotCounts[i], string.Empty);
                    sceneInventorySlotCounts[i].gameObject.SetActive(false);
                }
                if (i < sceneInventorySelectionBorders.Count && sceneInventorySelectionBorders[i] != null)
                    sceneInventorySelectionBorders[i].gameObject.SetActive(hasDoc && i == selectedDocumentDetailIndex);
            }

            if (selectedDocumentDetailIndex < 0 || selectedDocumentDetailIndex >= docs.Count)
            {
                if (sceneItemQuantityText != null) sceneItemQuantityText.gameObject.SetActive(false);
                SetComponentText(sceneItemNameText, "CHỌN TÀI LIỆU");
                SetComponentText(sceneItemDescriptionText, "Chọn một tài liệu trong danh sách để xem ảnh.");
                ResetItemDescriptionScroll();
                if (sceneItemPreviewImage != null) sceneItemPreviewImage.gameObject.SetActive(false);
                return;
            }

            CollectedDocument doc = docs[selectedDocumentDetailIndex];
            if (sceneItemQuantityText != null) sceneItemQuantityText.gameObject.SetActive(false);
            SetComponentText(sceneItemNameText, doc.title);
            string fullContent = string.IsNullOrWhiteSpace(doc.content) ? "Tài liệu đã thu thập." : doc.content.Trim();
            SetComponentText(sceneItemDescriptionText, fullContent);
            ResetItemDescriptionScroll();
            if (sceneItemPreviewImage != null)
            {
                Sprite resolvedPreview = doc.previewImage != null ? doc.previewImage : ResolveDocumentSprite(doc.documentId);
                sceneItemPreviewImage.sprite = resolvedPreview;
                sceneItemPreviewImage.preserveAspect = true;
                sceneItemPreviewImage.gameObject.SetActive(resolvedPreview != null);
            }
        }

        private void SelectHotbarSlot(int slotIndex)
        {
            if (boundInventory == null) boundInventory = FindFirstObjectByType<InventoryManager>();
            if (boundInventory == null || slotIndex < 0 || slotIndex >= 9) return;
            IReadOnlyList<InventoryEntry> entries = boundInventory.Items;
            if (entries == null || slotIndex >= entries.Count || entries[slotIndex].count <= 0) return;
            boundInventory.SetSelectedHotbarIndex(slotIndex);
            selectedInventoryDetailIndex = slotIndex;
            RefreshInventoryUI(boundInventory);
            UpdateSceneInventoryDetail(slotIndex);
        }

        private void UpdateSceneInventoryDetail(int selectedIdx)
        {
            if (sceneItemQuantityText != null) sceneItemQuantityText.gameObject.SetActive(true);
            for (int i = 0; i < sceneInventorySlotCounts.Count; i++)
                if (sceneInventorySlotCounts[i] != null) sceneInventorySlotCounts[i].gameObject.SetActive(true);

            if (boundInventory == null || selectedIdx < 0 || selectedIdx >= boundInventory.Items.Count)
            {
                SetComponentText(sceneItemNameText, "CHỌN VẬT PHẨM");
                SetComponentText(sceneItemQuantityText, "| số lượng: 00");
                SetComponentText(sceneItemDescriptionText, "Chọn một vật phẩm trong túi đồ để xem thông tin.");
                ResetItemDescriptionScroll();
                if (sceneItemPreviewImage != null) sceneItemPreviewImage.gameObject.SetActive(false);
                return;
            }
            InventoryEntry entry = boundInventory.Items[selectedIdx];
            SetComponentText(sceneItemNameText, entry.displayName);
            SetComponentText(sceneItemQuantityText, $"| số lượng: {entry.count:00}");
            SetComponentText(sceneItemDescriptionText, GetInventoryItemDescription(entry.category));
            ResetItemDescriptionScroll();
            if (sceneItemPreviewImage != null)
            {
                sceneItemPreviewImage.sprite = GetHotbarIcon(entry.itemId, entry.category);
                sceneItemPreviewImage.preserveAspect = true;
                sceneItemPreviewImage.gameObject.SetActive(sceneItemPreviewImage.sprite != null);
            }
        }

        private void ResetItemDescriptionScroll()
        {
            if (sceneItemDescriptionScroll == null || sceneItemDescriptionScroll.content == null) return;
            // Đổi nội dung -> tính lại chiều cao rồi đưa khung cuộn về đầu
            LayoutRebuilder.ForceRebuildLayoutImmediate(sceneItemDescriptionScroll.content);
            sceneItemDescriptionScroll.StopMovement();
            sceneItemDescriptionScroll.verticalNormalizedPosition = 1f;
        }

        private string GetInventoryItemDescription(ItemCategory category)
        {
            switch (category)
            {
                case ItemCategory.Ammo: return "Đạn súng ngắn tiêu chuẩn.\n\nR: Nạp đạn.";
                case ItemCategory.Handgun: return "Súng ngắn, hiệu quả ở tầm gần và trung bình. Tiếng súng có thể thu hút sự chú ý.\n\n1–9: Chọn ô vật phẩm  |  Chuột trái: Bắn  |  R: Nạp đạn.";
                case ItemCategory.Fuse: return "Cầu chì thay thế, dùng để khôi phục kết nối mạch điện.\n\nE: Tương tác tại vị trí lắp cầu chì.";
                case ItemCategory.Flashlight: return "Đèn pin giúp quan sát khu vực tối; ánh sáng có thể khiến sinh vật chú ý.\n\nQ: Bật / tắt đèn pin  |  V: Chuyển chế độ UV.";
                case ItemCategory.Chemical: return "Lọ hóa chất ăn mòn, có thể ném để tác động lên mục tiêu hoặc môi trường phù hợp.\n\nG: Ném khi đang cầm.";
                case ItemCategory.Knife: return "Dao phẫu thuật dùng để tấn công cận chiến. Độ bền giới hạn tối đa 3 lần đâm.\n\nChuột trái: Tấn công khi đang cầm dao.";
                case ItemCategory.Bandage: return "Băng gạc cơ bản dùng để xử lý vết thương và hồi phục sức khỏe.";
                case ItemCategory.Medkit: return "Bộ cứu thương dùng để hồi phục sức khỏe.";
                case ItemCategory.Wire: return "Dây điện / băng cách điện dùng để sửa chữa hoặc cách điện dây dẫn.\n\nE: Tương tác tại vị trí sửa chữa.";
                case ItemCategory.USB: return "USB chứa dữ liệu, mật khẩu hoặc nhật ký.\n\nE: Tương tác với máy tính hoặc thiết bị tương thích.";
                case ItemCategory.Keycard: return "Thẻ từ Ares cấp độ 3, dùng để mở các cửa có đầu đọc tương thích.\n\nE: Sử dụng tại đầu đọc thẻ.";
                case ItemCategory.Battery: return "Pin dự phòng dùng cho đèn pin. Pin được sử dụng khi bật đèn theo cơ chế trong game.";
                case ItemCategory.SampleVial: return "Mẫu vật sinh học được thu thập trong khu nghiên cứu. Dùng cho mục tiêu nhiệm vụ.";
                case ItemCategory.Tool: return "Dụng cụ hỗ trợ thao tác và sửa chữa trong khu nghiên cứu.";
                default: return "Vật phẩm thu thập được trong khu nghiên cứu.";
            }
        }

        private void BindSceneDocumentViewer()
        {
            // Dùng trực tiếp giao diện Document Viewer đã dựng trong GameplayHUD_Canvas.
            Transform canvasRoot = sceneGameplayHudCanvas != null
                ? sceneGameplayHudCanvas.transform
                : FindSceneTransformByName("GameplayHUD_Canvas");

            Transform panel = FindChildRecursive(canvasRoot, "DocumentViewerPanel");
            if (panel == null)
            {
                Debug.LogError("[GameHUDManager] Không tìm thấy DocumentViewerPanel trong GameplayHUD_Canvas.", this);
                return;
            }

            documentViewerRoot = panel.gameObject;
            Transform title = FindChildRecursive(panel, "DocumentTitle");
            Transform image = FindChildRecursive(panel, "DocumentImage");
            Transform hint = FindChildRecursive(panel, "DocumentHint");
            Transform close = FindChildRecursive(panel, "CloseButton");

            docViewerTitleText = title != null ? title.GetComponent<TMP_Text>() : null;
            docViewerImage = image != null ? image.GetComponent<Image>() : null;
            docViewerHintText = hint != null ? hint.GetComponent<TMP_Text>() : null;

            if (docViewerTitleText == null)
                Debug.LogWarning("[GameHUDManager] DocumentTitle thiếu component TextMeshProUGUI.", this);
            if (docViewerImage == null)
                Debug.LogWarning("[GameHUDManager] DocumentImage thiếu component Image.", this);
            if (docViewerHintText == null)
                Debug.LogWarning("[GameHUDManager] DocumentHint thiếu component TextMeshProUGUI.", this);

            if (close != null)
            {
                Button closeButton = close.GetComponent<Button>();
                if (closeButton != null)
                {
                    closeButton.onClick.RemoveListener(CloseDocumentViewer);
                    closeButton.onClick.AddListener(CloseDocumentViewer);
                }
                else
                {
                    Debug.LogWarning("[GameHUDManager] CloseButton thiếu component Button.", this);
                }
            }
            else
            {
                Debug.LogWarning("[GameHUDManager] Không tìm thấy CloseButton trong DocumentViewerPanel.", this);
            }

            if (docViewerImage != null)
            {
                docViewerImage.preserveAspect = true;
                docViewerImage.raycastTarget = false;
            }

            // Tạo sẵn thẻ giấy chữ dự phòng để không bao giờ bị màn hình đen trống nếu có tài liệu chưa gắn ảnh
            EnsureDocumentFallbackTextCard(panel);

            // Panel được thiết kế trong Scene nên chỉ bind và đảm bảo trạng thái ban đầu là đóng.
            documentViewerRoot.SetActive(false);
        }

        private void EnsureDocumentFallbackTextCard(Transform panel)
        {
            if (panel == null || docViewerFallbackCard != null) return;

            GameObject cardObj = new GameObject("DocumentFallbackPaper", typeof(RectTransform), typeof(Image));
            cardObj.transform.SetParent(panel, false);
            RectTransform cardRt = cardObj.GetComponent<RectTransform>();
            if (docViewerImage != null)
            {
                RectTransform imgRt = docViewerImage.rectTransform;
                cardRt.anchorMin = imgRt.anchorMin;
                cardRt.anchorMax = imgRt.anchorMax;
                cardRt.pivot = imgRt.pivot;
                cardRt.anchoredPosition = imgRt.anchoredPosition;
                cardRt.sizeDelta = imgRt.sizeDelta;
            }
            else
            {
                cardRt.anchorMin = new Vector2(0.5f, 0.5f);
                cardRt.anchorMax = new Vector2(0.5f, 0.5f);
                cardRt.pivot = new Vector2(0.5f, 0.5f);
                cardRt.anchoredPosition = Vector2.zero;
                cardRt.sizeDelta = new Vector2(680f, 640f);
            }

            Image cardBg = cardObj.GetComponent<Image>();
            cardBg.color = new Color(0.87f, 0.82f, 0.71f, 0.98f);
            cardBg.raycastTarget = false;

            Text bodyText = CreateText("DocumentFallbackBody", cardObj.transform, string.Empty, 22, new Color(0.13f, 0.11f, 0.09f, 1f), TextAnchor.UpperLeft);
            bodyText.horizontalOverflow = HorizontalWrapMode.Wrap;
            bodyText.verticalOverflow = VerticalWrapMode.Overflow;
            bodyText.lineSpacing = 1.22f;
            RectTransform bodyRt = bodyText.GetComponent<RectTransform>();
            bodyRt.anchorMin = Vector2.zero;
            bodyRt.anchorMax = Vector2.one;
            bodyRt.offsetMin = new Vector2(44f, 40f);
            bodyRt.offsetMax = new Vector2(-44f, -40f);

            docViewerFallbackCard = cardObj;
            docViewerBodyText = bodyText;
            docViewerFallbackCard.SetActive(false);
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
                }
                else if (string.Equals(objectName, "Button_Apply", StringComparison.OrdinalIgnoreCase))
                {
                    button.onClick.RemoveListener(ApplySceneSettingsAndClose);
                    button.onClick.AddListener(ApplySceneSettingsAndClose);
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

        private void BindSceneGameOverCanvas()
        {
            Transform canvasTransform = FindSceneTransformByName("GameOverCanvas");
            if (canvasTransform == null)
            {
                Debug.LogWarning("[GameHUDManager] Không tìm thấy GameOverCanvas trong Scene. Sẽ dùng Game Over UI dự phòng.", this);
                return;
            }

            sceneGameOverCanvas = canvasTransform.gameObject;
            sceneGameOverCanvas.SetActive(false);

            // Gắn chức năng vào hai Button đã được thiết kế thủ công trong Scene.
            Transform retryTransform = FindChildRecursive(canvasTransform, "RetryButton");
            Transform mainMenuTransform = FindChildRecursive(canvasTransform, "MainMenuButton");

            Button retryButton = retryTransform != null ? retryTransform.GetComponent<Button>() : null;
            Button mainMenuButton = mainMenuTransform != null ? mainMenuTransform.GetComponent<Button>() : null;

            if (retryButton != null)
            {
                retryButton.onClick.RemoveListener(HandleGameOverRetryClicked);
                retryButton.onClick.AddListener(HandleGameOverRetryClicked);
            }
            else
            {
                Debug.LogError("[GameHUDManager] Không tìm thấy Button component trên RetryButton.", this);
            }

            if (mainMenuButton != null)
            {
                mainMenuButton.onClick.RemoveListener(HandleGameOverMainMenuClicked);
                mainMenuButton.onClick.AddListener(HandleGameOverMainMenuClicked);
            }
            else
            {
                Debug.LogError("[GameHUDManager] Không tìm thấy Button component trên MainMenuButton.", this);
            }
        }

        private void HandleGameOverRetryClicked()
        {
            if (GameFlowManager.Instance != null)
                GameFlowManager.Instance.ReloadFromCheckpoint();
        }

        private void HandleGameOverMainMenuClicked()
        {
            if (GameFlowManager.Instance != null)
                GameFlowManager.Instance.ReturnToMainMenu();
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

            float[] offsets = { -0.14f, 0.0f, 0.14f };
            float[] widths = { 0.022f, 0.028f, 0.020f };

            for (int y = 0; y < height; y++)
            {
                float ny = (float)y / height;
                for (int x = 0; x < width; x++)
                {
                    float nx = (float)x / width;
                    float alpha = 0f;

                    float diag = nx - ny;
                    float along = (nx + ny) * 0.5f;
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

            GameObject header = CreatePanel("HeaderBar", frame.transform, new Vector2(0.5f, 1f), new Vector2(0f, -28f), new Vector2(1036f, 44f), new Color(0.06f, 0.11f, 0.14f, 1f));
            cctvRecIndicatorText = CreateText("RecLabel", header.transform, "[ REC ]  HỆ THỐNG GIÁM SÁT AN NINH TẦNG 2", 16, new Color(1.0f, 0.24f, 0.22f, 1f), TextAnchor.MiddleLeft);
            RectTransform recRt = cctvRecIndicatorText.GetComponent<RectTransform>();
            recRt.offsetMin = new Vector2(16f, 0f);
            recRt.offsetMax = new Vector2(-380f, 0f);

            cctvCamTitleText = CreateText("CamLabel", header.transform, "CAM-01", 16, new Color(0.70f, 0.96f, 0.94f, 1f), TextAnchor.MiddleRight);
            RectTransform camRt = cctvCamTitleText.GetComponent<RectTransform>();
            camRt.offsetMin = new Vector2(400f, 0f);
            camRt.offsetMax = new Vector2(-16f, 0f);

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

            GameObject statusBar = CreatePanel("StatusBanner", frame.transform, new Vector2(0.5f, 1f), new Vector2(0f, -552f), new Vector2(960f, 36f), new Color(0.05f, 0.16f, 0.14f, 0.90f));
            cctvStatusBannerBg = statusBar.GetComponent<Image>();
            cctvStatusBannerBg.raycastTarget = false;
            cctvStatusBannerText = CreateText("StatusText", statusBar.transform, "TRẠNG THÁI AN NINH: ĐANG QUÉT...", 15, new Color(0.42f, 0.96f, 0.72f, 1f), TextAnchor.MiddleCenter);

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
            // Không dựng UI bằng code nữa: sử dụng Canvas MiniQuest1Canvas đã thiết kế trong Scene.
            Transform root = FindSceneTransformByName("MiniQuest1Root");
            if (root == null)
            {
                Debug.LogError("[GameHUDManager] Không tìm thấy MiniQuest1Root trong Scene. Mini Quest 1 sẽ không thể mở.", this);
                return;
            }

            passcodePopupRoot = root.gameObject;

            for (int i = 0; i < passcodeDigitTexts.Length; i++)
            {
                Transform digit = FindChildRecursive(root, $"Digit_{i + 1}");
                passcodeDigitTexts[i] = digit != null ? digit.GetComponent<TMP_Text>() : null;
                if (passcodeDigitTexts[i] == null)
                    Debug.LogError($"[GameHUDManager] Thiếu TMP_Text trên Digit_{i + 1}.", this);
            }

            Transform status = FindChildRecursive(root, "StatusText");
            passcodeStatusText = status != null ? status.GetComponent<TMP_Text>() : null;
            if (passcodeStatusText == null)
                Debug.LogWarning("[GameHUDManager] Không tìm thấy TMP_Text StatusText. Bảng mã vẫn hoạt động nhưng không hiện thông báo.", this);

            // Nút số 1-9.
            for (int digit = 1; digit <= 9; digit++)
            {
                char digitValue = (char)('0' + digit);
                BindPasscodeButton(root, $"Button_{digit}", () => onDigitClicked?.Invoke(digitValue));
            }

            // Ba nút hàng cuối: XÓA, 0, OK.
            BindPasscodeButton(root, "Button_Delete", () => onClearClicked?.Invoke());
            BindPasscodeButton(root, "Button_0", () => onDigitClicked?.Invoke('0'));
            BindPasscodeButton(root, "Button_OK", () => onSubmitClicked?.Invoke());
            BindPasscodeButton(root, "CloseButton", () => onCloseClicked?.Invoke());

            UpdatePasscodeDisplay(string.Empty, string.Empty, Color.white);
            passcodePopupRoot.SetActive(false);
        }

        private void BindPasscodeButton(Transform root, string objectName, UnityEngine.Events.UnityAction callback)
        {
            Transform buttonTransform = FindChildRecursive(root, objectName);
            if (buttonTransform == null)
            {
                Debug.LogError($"[GameHUDManager] Không tìm thấy nút {objectName} trong MiniQuest1Root.", this);
                return;
            }

            Button button = buttonTransform.GetComponent<Button>();
            if (button == null)
            {
                Debug.LogError($"[GameHUDManager] {objectName} chưa có component Button. Hãy dùng UI > Button - TextMeshPro.", buttonTransform);
                return;
            }

            button.onClick.AddListener(callback);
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
