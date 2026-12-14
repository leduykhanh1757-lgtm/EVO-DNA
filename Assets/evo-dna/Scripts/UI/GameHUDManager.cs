using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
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
            (instance != null &&
             ((instance.inventoryPopupRoot != null && instance.inventoryPopupRoot.activeSelf) ||
              (instance.helpPopupRoot != null && instance.helpPopupRoot.activeSelf) ||
              (instance.documentViewerRoot != null && instance.documentViewerRoot.activeSelf) ||
              (instance.confirmDialogRoot != null && instance.confirmDialogRoot.activeSelf)));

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
        private readonly Text[] hotbarSlotTexts = new Text[9];
        private readonly string[] hotbarSlotItemIds = new string[9];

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

        // Game Flow Screens: Main Menu, Pause, Settings, Game Over
        private GameObject mainMenuRoot;
        private GameObject continueMainBtnObj;
        private GameObject pauseMenuRoot;
        private GameObject gameOverRoot;
        private GameObject settingsRoot;
        private Text settingsVolumeText;
        private Text settingsSensText;
        private Text settingsInvertText;
        private Text settingsQualityText;
        private Text settingsVSyncText;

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
            BuildHUDCanvas();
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

        public void ShowFlowScreen(GameFlowState state)
        {
            if (mainMenuRoot != null) mainMenuRoot.SetActive(state == GameFlowState.MainMenu);
            if (continueMainBtnObj != null) continueMainBtnObj.SetActive(GameFlowManager.HasStartedSession);
            if (pauseMenuRoot != null) pauseMenuRoot.SetActive(state == GameFlowState.Paused);
            if (gameOverRoot != null) gameOverRoot.SetActive(state == GameFlowState.GameOver);
            if (settingsRoot != null) settingsRoot.SetActive(state == GameFlowState.Settings);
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

        private void HideSubPopupsOnly()
        {
            if (inventoryPopupRoot != null) inventoryPopupRoot.SetActive(false);
            if (helpPopupRoot != null) helpPopupRoot.SetActive(false);
            if (documentViewerRoot != null) documentViewerRoot.SetActive(false);
            if (confirmDialogRoot != null) confirmDialogRoot.SetActive(false);
        }

        public void CloseAllOverlayPopups()
        {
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

            // 1. Cập nhật Thanh Hành Trang 9 ô luôn hiển thị ở giữa dưới màn hình (GDD Bảng 5.1)
            for (int i = 0; i < 9; i++)
            {
                if (hotbarSlotBgs[i] == null || hotbarSlotTexts[i] == null) continue;

                bool isSelected = (i == selectedIdx);
                hotbarSlotBgs[i].color = isSelected
                    ? new Color(0.16f, 0.48f, 0.56f, 0.94f)
                    : new Color(0.06f, 0.09f, 0.14f, 0.84f);

                if (i < count)
                {
                    InventoryEntry e = entries[i];
                    hotbarSlotItemIds[i] = e.itemId;
                    string shortName = e.displayName.Length > 10 ? e.displayName.Substring(0, 10) : e.displayName;
                    hotbarSlotTexts[i].text = $"[{i + 1}]\n{shortName}\nx{e.count}";
                    hotbarSlotTexts[i].color = Color.white;
                }
                else
                {
                    hotbarSlotItemIds[i] = string.Empty;
                    hotbarSlotTexts[i].text = $"[{i + 1}]\n---";
                    hotbarSlotTexts[i].color = new Color(0.45f, 0.52f, 0.60f, 0.8f);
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
            hudCanvas.sortingOrder = 100;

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
            BuildInventoryPopup();
            BuildDocumentViewerPopup();
            BuildConfirmDialogPopup();
            BuildHelpPopup();
            BuildPasscodePopup();

            // 11. Luồng màn hình chính: Main Menu, Pause, Settings, Game Over
            BuildMainMenuScreen();
            BuildPauseMenuScreen();
            BuildSettingsScreen();
            BuildGameOverScreen();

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
            const float slotW = 86f;
            const float slotH = 68f;
            const float gap = 6f;
            float totalW = 9 * slotW + 8 * gap + 16f;

            GameObject barRoot = CreatePanel("BottomHotbar9", transform, new Vector2(0.5f, 0f), new Vector2(0f, 48f), new Vector2(totalW, slotH + 12f), new Color(0.03f, 0.05f, 0.08f, 0.72f));
            barRoot.GetComponent<Image>().raycastTarget = false;

            float startX = -((9 * slotW + 8 * gap) * 0.5f) + slotW * 0.5f;
            for (int i = 0; i < 9; i++)
            {
                int slotIdx = i;
                GameObject slotObj = CreatePanel($"HotbarSlot_{i + 1}", barRoot.transform, new Vector2(0.5f, 0.5f), new Vector2(startX + i * (slotW + gap), 0f), new Vector2(slotW, slotH), new Color(0.06f, 0.09f, 0.14f, 0.84f));
                Button btn = slotObj.AddComponent<Button>();
                btn.onClick.AddListener(() => HandleInventorySlotClicked(slotIdx));

                hotbarSlotBgs[i] = slotObj.GetComponent<Image>();
                hotbarSlotTexts[i] = CreateText("SlotTxt", slotObj.transform, $"[{i + 1}]\n---", 13, new Color(0.5f, 0.56f, 0.64f, 0.8f), TextAnchor.MiddleCenter);
                hotbarSlotItemIds[i] = string.Empty;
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

            GameObject helpBtnObj = CreatePanel("Btn_HelpHUD", transform, new Vector2(1f, 1f), new Vector2(-312f, -44f), new Vector2(180f, 54f), new Color(0.11f, 0.14f, 0.2f, 0.92f));
            Button helpBtn = helpBtnObj.AddComponent<Button>();
            helpBtn.onClick.AddListener(ToggleHelpPopup);

            GameObject qBadge = CreatePanel("HelpIconBadge", helpBtnObj.transform, new Vector2(0f, 0.5f), new Vector2(24f, 0f), new Vector2(28f, 28f), new Color(0.85f, 0.62f, 0.18f, 1f));
            CreateText("QMark", qBadge.transform, "?", 19, new Color(0.08f, 0.08f, 0.1f, 1f), TextAnchor.MiddleCenter);

            GameObject helpLabelObj = new GameObject("HelpLabel");
            helpLabelObj.transform.SetParent(helpBtnObj.transform, false);
            RectTransform hlRt = helpLabelObj.AddComponent<RectTransform>();
            hlRt.anchorMin = Vector2.zero;
            hlRt.anchorMax = Vector2.one;
            hlRt.offsetMin = new Vector2(44f, 0f);
            hlRt.offsetMax = new Vector2(-6f, 0f);
            Text helpLabel = helpLabelObj.AddComponent<Text>();
            helpLabel.font = defaultFont;
            helpLabel.text = "HƯỚNG DẪN\n[F1 / Esc]";
            helpLabel.fontSize = 14;
            helpLabel.fontStyle = FontStyle.Bold;
            helpLabel.color = new Color(1f, 0.94f, 0.72f, 1f);
            helpLabel.alignment = TextAnchor.MiddleLeft;
            helpLabel.raycastTarget = false;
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

        private void BuildMainMenuScreen()
        {
            mainMenuRoot = CreateFullScreenOverlay("MainMenuScreen", new Color(0.02f, 0.03f, 0.05f, 0.94f));

            GameObject card = CreatePanel("MainMenuCard", mainMenuRoot.transform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(540f, 520f), new Color(0.06f, 0.09f, 0.13f, 0.96f));
            AddPanelOutline(card, new Color(0.18f, 0.52f, 0.62f, 0.85f), 2f);
            CreateTextAt(card.transform, "GameTitle", "EVO-DNA", 52, new Color(0.28f, 0.88f, 0.96f, 1f), new Vector2(0f, 185f), new Vector2(480f, 70f));
            CreateTextAt(card.transform, "Subtitle", "KINH DỊ SINH TỒN / GIẢI ĐỐ 3D — TẦNG 1", 16, new Color(0.78f, 0.86f, 0.92f, 1f), new Vector2(0f, 132f), new Vector2(480f, 30f));

            CreateButton(card.transform, "BẮT ĐẦU GAME", new Vector2(0f, 52f), new Vector2(340f, 52f), () => GameFlowManager.Instance.StartNewGame(), new Color(0.14f, 0.48f, 0.36f, 1f));

            GameObject contBtn = CreatePanel("Btn_Continue", card.transform, new Vector2(0.5f, 0.5f), new Vector2(0f, -14f), new Vector2(340f, 50f), new Color(0.16f, 0.36f, 0.52f, 1f));
            contBtn.AddComponent<Button>().onClick.AddListener(() => GameFlowManager.Instance.ContinueGame());
            CreateText("Label", contBtn.transform, "TIẾP TỤC", 18, Color.white, TextAnchor.MiddleCenter);
            continueMainBtnObj = contBtn;
            continueMainBtnObj.SetActive(false);

            CreateButton(card.transform, "CÀI ĐẶT", new Vector2(0f, -80f), new Vector2(340f, 50f), () => GameFlowManager.Instance.OpenSettings(), new Color(0.18f, 0.24f, 0.32f, 1f));
            CreateButton(card.transform, "THOÁT GAME", new Vector2(0f, -146f), new Vector2(340f, 50f), () => GameFlowManager.Instance.QuitGame(), new Color(0.48f, 0.16f, 0.16f, 1f));

            CreateTextAt(card.transform, "WarningNote", "Cảnh báo: Trò chơi có yếu tố kinh dị, bóng tối và âm thanh đột ngột.", 13, new Color(0.65f, 0.70f, 0.76f, 1f), new Vector2(0f, -218f), new Vector2(490f, 36f));
            mainMenuRoot.SetActive(false);
        }

        private void BuildPauseMenuScreen()
        {
            pauseMenuRoot = CreateFullScreenOverlay("PauseMenuScreen", new Color(0.02f, 0.03f, 0.06f, 0.78f));

            GameObject card = CreatePanel("PauseCard", pauseMenuRoot.transform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(440f, 420f), new Color(0.06f, 0.09f, 0.14f, 0.97f));
            AddPanelOutline(card, new Color(0.18f, 0.48f, 0.58f, 0.85f), 2f);
            CreateTextAt(card.transform, "PauseTitle", "TẠM DỪNG", 32, new Color(0.90f, 0.96f, 1f, 1f), new Vector2(0f, 152f), new Vector2(380f, 48f));

            CreateButton(card.transform, "TIẾP TỤC [Esc]", new Vector2(0f, 70f), new Vector2(310f, 48f), () => GameFlowManager.Instance.ResumeGame(), new Color(0.14f, 0.48f, 0.34f, 1f));
            CreateButton(card.transform, "HƯỚNG DẪN ĐIỀU KHIỂN", new Vector2(0f, 6f), new Vector2(310f, 48f), ToggleHelpPopup, new Color(0.22f, 0.34f, 0.46f, 1f));
            CreateButton(card.transform, "CÀI ĐẶT", new Vector2(0f, -58f), new Vector2(310f, 48f), () => GameFlowManager.Instance.OpenSettings(), new Color(0.18f, 0.24f, 0.32f, 1f));
            CreateButton(card.transform, "VỀ MÀN HÌNH CHÍNH", new Vector2(0f, -122f), new Vector2(310f, 48f), () => GameFlowManager.Instance.ReturnToMainMenu(), new Color(0.50f, 0.17f, 0.17f, 1f));

            pauseMenuRoot.SetActive(false);
        }

        private void BuildSettingsScreen()
        {
            settingsRoot = CreateFullScreenOverlay("SettingsScreen", new Color(0.02f, 0.03f, 0.06f, 0.88f));

            GameObject card = CreatePanel("SettingsCard", settingsRoot.transform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(620f, 520f), new Color(0.06f, 0.09f, 0.14f, 0.98f));
            AddPanelOutline(card, new Color(0.18f, 0.48f, 0.58f, 0.85f), 2f);
            CreateTextAt(card.transform, "SettingsTitle", "CÀI ĐẶT HỆ THỐNG", 26, new Color(0.32f, 0.90f, 0.96f, 1f), new Vector2(0f, 212f), new Vector2(560f, 42f));

            settingsVolumeText = CreateSettingStepperRow(card.transform, "Âm lượng tổng (Master Volume)", 132f,
                () => GameFlowManager.Instance.AdjustMasterVolume(-0.1f),
                () => GameFlowManager.Instance.AdjustMasterVolume(0.1f));

            settingsSensText = CreateSettingStepperRow(card.transform, "Độ nhạy chuột (Mouse Sensitivity)", 72f,
                () => GameFlowManager.Instance.AdjustMouseSensitivity(-0.03f),
                () => GameFlowManager.Instance.AdjustMouseSensitivity(0.03f));

            settingsInvertText = CreateSettingToggleRow(card.transform, "Đảo ngược trục Y chuột", 12f,
                () => GameFlowManager.Instance.ToggleInvertY());

            settingsQualityText = CreateSettingToggleRow(card.transform, "Chất lượng đồ họa (Quality)", -48f,
                () => GameFlowManager.Instance.CycleQualityPreset());

            settingsVSyncText = CreateSettingToggleRow(card.transform, "Đồng bộ khung hình (V-Sync)", -108f,
                () => GameFlowManager.Instance.ToggleVSync());

            CreateButton(card.transform, "KHÔI PHỤC MẶC ĐỊNH", new Vector2(-135f, -196f), new Vector2(240f, 46f), () => GameFlowManager.Instance.ResetSettingsToDefault(), new Color(0.42f, 0.30f, 0.12f, 1f));
            CreateButton(card.transform, "LƯU & QUAY LẠI [Esc]", new Vector2(135f, -196f), new Vector2(240f, 46f), () => GameFlowManager.Instance.CloseSettings(), new Color(0.14f, 0.48f, 0.34f, 1f));

            settingsRoot.SetActive(false);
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
}
