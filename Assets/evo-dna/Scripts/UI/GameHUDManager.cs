using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using EvoDNA.Player;
using EvoDNA.Systems;
using EvoDNA.Interaction;

namespace EvoDNA.UI
{
    /// <summary>
    /// Hệ thống UI tập trung duy nhất trên Canvas (Zero-GC):
    /// Crosshair, Nhãn tương tác, Thông báo, Trạng thái Vũ khí, Hiệu ứng Máu, Popup Mật mã,
    /// Icon & Popup Túi Đồ (góc trên phải), và Nút & Popup Hướng Dẫn Điều Khiển.
    /// </summary>
    public class GameHUDManager : MonoBehaviour
    {
        private static GameHUDManager instance;

        public static bool HasInstance => instance != null;

        public static bool IsAnyOverlayPopupOpen =>
            CircuitPuzzleUI.IsPuzzleOpen ||
            (instance != null &&
             ((instance.inventoryPopupRoot != null && instance.inventoryPopupRoot.activeSelf) ||
              (instance.helpPopupRoot != null && instance.helpPopupRoot.activeSelf)));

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

        private GameObject promptPanel;
        private Text promptText;
        private string lastPromptValue = string.Empty;

        private GameObject notificationPanel;
        private Text notificationText;
        private float notificationTimer;
        private string lastNotificationValue = string.Empty;

        private GameObject weaponPanel;
        private Text weaponText;
        private string lastWeaponValue = string.Empty;

        // Flashlight Battery HUD
        private GameObject batteryPanel;
        private readonly Image[] batteryBars = new Image[4];
        private Text batteryReserveText;

        private FlashlightBattery boundBattery;
        private FlashlightController boundFlashlight;

        private int lastBatteryBarCount = -1;
        private int lastReserveBatteryCount = -1;

        // Top-left Objective HUD (ẩn mặc định, chỉ hiện khi mở khóa điều kiện và tự ẩn sau khi hoàn thành)
        private GameObject objectivePanel;
        private Text objectiveText;
        private string lastObjectiveValue = string.Empty;
        private float objectiveAutoHideTimer;

        // Top-right HUD buttons (Túi đồ & Hướng dẫn)
        private Text bagBadgeText;
        private GameObject inventoryPopupRoot;
        private Text inventoryEmptyText;
        private readonly List<GameObject> inventorySlotObjects = new List<GameObject>(10);
        private readonly List<Text> inventorySlotLabels = new List<Text>(10);
        private readonly List<string> inventorySlotItemIds = new List<string>(10);

        private GameObject helpPopupRoot;
        private CircuitPuzzleUI circuitPuzzleUI;

        // Bound player references
        private FirstPersonController boundPlayer;
        private InventoryManager boundInventory;
        private InteractionRaycast boundInteraction;

        // Passcode Popup UI
        private GameObject passcodePopupRoot;
        private Text passcodeTitleText;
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
            // Tuyệt đối không gắn Canvas UI trực tiếp lên Player_POV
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

            // Liên kết hệ thống đèn pin
            if (boundPlayer != null)
            {
                boundBattery = boundPlayer.GetComponent<FlashlightBattery>();
                boundFlashlight = boundPlayer.GetComponent<FlashlightController>();
            }

            RefreshInventoryUI(boundInventory);
            _ = QuestManager.Instance;
        }

        private void Update()
        {
            UpdateBatteryHUD();

            if (notificationTimer > 0f)
            {
                notificationTimer -= Time.deltaTime;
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
        }

        // =====================================================================
        // TÚI ĐỒ & HƯỚNG DẪN POPUPS
        // =====================================================================

        public void ToggleInventoryPopup()
        {
            if (inventoryPopupRoot == null) return;

            bool willOpen = !inventoryPopupRoot.activeSelf;
            if (willOpen)
            {
                if (helpPopupRoot != null) helpPopupRoot.SetActive(false);
                if (boundInventory == null) boundInventory = FindFirstObjectByType<InventoryManager>();
                RefreshInventoryUI(boundInventory);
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
                if (inventoryPopupRoot != null) inventoryPopupRoot.SetActive(false);
                helpPopupRoot.SetActive(true);
                SetCursorAndPlayerLock(true);
            }
            else
            {
                helpPopupRoot.SetActive(false);
                SetCursorAndPlayerLock(false);
            }
        }

        public void OpenCircuitPuzzle(string doorTitle, Action onSolved, Action onClosed)
        {
            if (inventoryPopupRoot != null) inventoryPopupRoot.SetActive(false);
            if (helpPopupRoot != null) helpPopupRoot.SetActive(false);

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

        public void CloseAllOverlayPopups()
        {
            if (inventoryPopupRoot != null) inventoryPopupRoot.SetActive(false);
            if (helpPopupRoot != null) helpPopupRoot.SetActive(false);
            if (circuitPuzzleUI != null && CircuitPuzzleUI.IsPuzzleOpen)
            {
                circuitPuzzleUI.Close(invokeClosedCallback: false);
            }
            SetCursorAndPlayerLock(false);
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

        public void RefreshInventoryUI(InventoryManager inv)
        {
            if (inv != null) boundInventory = inv;

            int totalCount = boundInventory != null ? boundInventory.TotalItemCount : 0;
            if (bagBadgeText != null)
            {
                bagBadgeText.text = totalCount.ToString();
            }

            if (inventoryPopupRoot == null) return;

            IReadOnlyList<InventoryEntry> entries = boundInventory != null ? boundInventory.Items : null;
            int count = entries != null ? entries.Count : 0;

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
                    if (entry.category == ItemCategory.Medkit)
                        actionHint = "[Bấm để DÙNG +45 HP]";
                    else if (entry.category == ItemCategory.USB)
                        actionHint = "[Bấm để ĐỌC DỮ LIỆU]";
                    else if (entry.category == ItemCategory.Flashlight)
                    {
                        bool hasUV = boundFlashlight != null && boundFlashlight.HasUVUpgrade;
                        actionHint = hasUV ? "[Đã mở khóa: Q / V]" : "[Q | UV chưa mở khóa]";
                    }
                    else if (entry.category == ItemCategory.Knife)
                        actionHint = "[Đã mở khóa: Phím E]";
                    else if (entry.category == ItemCategory.Handgun)
                        actionHint = "[Đã mở khóa: Phím R]";
                    else if (entry.category == ItemCategory.Fuse)
                        actionHint = "[Gắn vào Cửa Điện]";
                    else if (boundInventory != null && boundInventory.HasStoredPropInstance(entry.itemId))
                        actionHint = "[Bấm để LẤY RA TAY]";
                    else
                        actionHint = "[Vật phẩm Túi đồ]";

                    inventorySlotLabels[i].text = $"[{i + 1}]  {entry.displayName}  x{entry.count}     {actionHint}";
                }
                else
                {
                    inventorySlotObjects[i].SetActive(false);
                    inventorySlotItemIds[i] = string.Empty;
                }
            }
        }

        public void HandleInventorySlotClicked(int slotIndex)
        {
            if (boundInventory == null || slotIndex < 0 || slotIndex >= inventorySlotItemIds.Count) return;

            string id = inventorySlotItemIds[slotIndex];
            if (string.IsNullOrEmpty(id)) return;

            if (boundInventory.TryUseItemFromBag(id, out DraggableProp retrievedProp))
            {
                RefreshInventoryUI(boundInventory);
                if (retrievedProp != null)
                {
                    CloseAllOverlayPopups();
                    if (boundInteraction == null) boundInteraction = FindFirstObjectByType<InteractionRaycast>();
                    if (boundInteraction != null)
                    {
                        boundInteraction.EquipCarriedPropFromBag(retrievedProp);
                    }
                }
            }
        }

        // =====================================================================
        // HUD CƠ BẢN (PROMPT, THÔNG BÁO, VŨ KHÍ, MÁU, MẬT MÃ)
        // =====================================================================

        public void SetObjectiveText(string newObjective)
        {
            if (objectivePanel == null || objectiveText == null) return;

            objectiveAutoHideTimer = 0f;
            bool show = !string.IsNullOrEmpty(newObjective);
            if (objectivePanel.activeSelf != show)
            {
                objectivePanel.SetActive(show);
            }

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
            if (promptPanel.activeSelf != shouldShow)
            {
                promptPanel.SetActive(shouldShow);
            }

            if (shouldShow && !string.Equals(lastPromptValue, prompt, StringComparison.Ordinal))
            {
                lastPromptValue = prompt;
                promptText.text = prompt;
            }
        }

        public void ShowNotification(string message, float duration = 1.6f)
        {
            if (notificationPanel == null || string.IsNullOrEmpty(message)) return;

            notificationTimer = duration;
            if (!notificationPanel.activeSelf)
            {
                notificationPanel.SetActive(true);
            }

            if (!string.Equals(lastNotificationValue, message, StringComparison.Ordinal))
            {
                lastNotificationValue = message;
                notificationText.text = message;
            }
        }

        public void SetWeaponHUD(bool visible, string statusText)
        {
            if (weaponPanel == null) return;

            if (weaponPanel.activeSelf != visible)
            {
                weaponPanel.SetActive(visible);
            }

            if (visible && !string.Equals(lastWeaponValue, statusText, StringComparison.Ordinal))
            {
                lastWeaponValue = statusText;
                weaponText.text = statusText;
            }
        }

        public void SetBloodOverlay(Texture2D bloodTexture, float alpha)
        {
            if (bloodOverlayImage == null) return;

            bool show = bloodTexture != null && alpha > 0.01f;
            if (bloodOverlayImage.gameObject.activeSelf != show)
            {
                bloodOverlayImage.gameObject.SetActive(show);
            }

            if (show)
            {
                if (bloodOverlayImage.texture != bloodTexture)
                {
                    bloodOverlayImage.texture = bloodTexture;
                }
                bloodOverlayImage.color = new Color(1f, 1f, 1f, Mathf.Clamp01(alpha));
            }
        }

        public void OpenPasscodePopup(
            string doorTitle,
            Action<char> digitCallback,
            Action clearCallback,
            Action submitCallback,
            Action closeCallback)
        {
            if (passcodePopupRoot == null) return;

            CloseAllOverlayPopups();
            onDigitClicked = digitCallback;
            onClearClicked = clearCallback;
            onSubmitClicked = submitCallback;
            onCloseClicked = closeCallback;

            passcodeTitleText.text = $"KHÓA ĐIỆN TỬ - {doorTitle.ToUpper()}";
            UpdatePasscodeDisplay(string.Empty, "NHẬP MẬT MÃ ĐỂ MỞ CỬA", new Color(0.8f, 0.95f, 1f, 1f));
            passcodePopupRoot.SetActive(true);
        }

        public void UpdatePasscodeDisplay(string currentCode, string statusMsg, Color statusColor)
        {
            if (passcodePopupRoot == null) return;

            passcodeScreenText.text = string.IsNullOrEmpty(currentCode) ? "_ _ _ _ _" : currentCode;
            passcodeStatusText.text = statusMsg;
            passcodeStatusText.color = statusColor;
        }

        public void ClosePasscodePopup()
        {
            if (passcodePopupRoot != null && passcodePopupRoot.activeSelf)
            {
                passcodePopupRoot.SetActive(false);
            }
        }

        // =====================================================================
        // KHỞI TẠO CANVAS UI TẬP TRUNG (ZERO EXTERNAL ASSETS)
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
            crossImg.color = new Color(1f, 1f, 1f, 0.85f);
            crossImg.raycastTarget = false;

            // 3. Nhãn tương tác [F] / [T] / [G]
            promptPanel = CreatePanel("InteractPromptPanel", transform, new Vector2(0.5f, 0.5f), new Vector2(0f, -62f), new Vector2(780f, 52f), new Color(0.05f, 0.07f, 0.1f, 0.88f));
            promptText = CreateText("PromptText", promptPanel.transform, string.Empty, 22, new Color(1f, 0.92f, 0.45f, 1f), TextAnchor.MiddleCenter);
            promptPanel.SetActive(false);

            // 4. Thông báo ngắn giữa màn hình
            notificationPanel = CreatePanel("NotificationPanel", transform, new Vector2(0.5f, 0.5f), new Vector2(0f, 95f), new Vector2(640f, 48f), new Color(0.05f, 0.09f, 0.14f, 0.9f));
            notificationText = CreateText("NotificationText", notificationPanel.transform, string.Empty, 22, new Color(0.82f, 0.96f, 1f, 1f), TextAnchor.MiddleCenter);
            notificationPanel.SetActive(false);

            // 5. Thanh trạng thái Vũ khí góc dưới phải
            weaponPanel = CreatePanel("WeaponHUDPanel", transform, new Vector2(1f, 0f), new Vector2(-280f, 42f), new Vector2(520f, 46f), new Color(0.05f, 0.07f, 0.1f, 0.85f));
            weaponText = CreateText("WeaponText", weaponPanel.transform, string.Empty, 20, Color.white, TextAnchor.MiddleCenter);
            weaponPanel.SetActive(false);

            // Khởi tạo HUD pin
            BuildBatteryHUD();

            // 6. Góc trên trái: Mục tiêu nhiệm vụ hiện tại (mặc định ẩn, chỉ hiện khi người chơi phát hiện trở ngại/manh mối)
            objectivePanel = CreatePanel("ObjectiveHUDPanel", transform, new Vector2(0f, 1f), new Vector2(236f, -60f), new Vector2(440f, 92f), new Color(0.05f, 0.08f, 0.13f, 0.84f));
            objectiveText = CreateText(
                "ObjectiveText",
                objectivePanel.transform,
                string.Empty,
                16,
                new Color(0.92f, 0.96f, 1f, 1f),
                TextAnchor.MiddleLeft);
            objectiveText.lineSpacing = 1.25f;
            RectTransform objRt = objectiveText.GetComponent<RectTransform>();
            objRt.offsetMin = new Vector2(16f, 8f);
            objRt.offsetMax = new Vector2(-12f, -8f);
            objectivePanel.SetActive(false);

            // 7. Góc trên phải: Túi Đồ [Tab] & Nút Hướng Dẫn [1]
            BuildTopRightActionBar();

            // 7. Các Popup: Túi Đồ, Hướng Dẫn Điều Khiển, và Mật Mã
            BuildInventoryPopup();
            BuildHelpPopup();
            BuildPasscodePopup();
        }

        private void UpdateBatteryHUD()
        {
            if (batteryPanel == null)
                return;

            if (boundBattery == null || boundFlashlight == null)
            {
                batteryPanel.SetActive(false);
                return;
            }

            float percentage = boundBattery.BatteryPercentage;

            // Chỉ hiện khi có đèn pin và đang bật đèn
            // hoặc năng lượng pin dưới 25%
            bool shouldShow = boundFlashlight.HasFlashlight &&
                (boundFlashlight.IsFlashlightOn || percentage < 0.25f);

            if (batteryPanel.activeSelf != shouldShow)
            {
                batteryPanel.SetActive(shouldShow);
            }

            if (!shouldShow)
                return;

            // Tính số vạch năng lượng
            int activeBars = Mathf.Clamp(
                Mathf.CeilToInt(percentage * 4f), 0, 4
            );

            // Chỉ cập nhật khi số vạch thay đổi
            if (activeBars != lastBatteryBarCount)
            {
                lastBatteryBarCount = activeBars;

                Color activeColor = activeBars == 1
                    ? new Color(1f, 0.8f, 0.4f, 1f)
                    : new Color(0.82f, 0.96f, 1f, 1f);

                Color emptyColor = new Color(
                    0.22f, 0.26f, 0.31f, 1f
                );

                for (int i = 0; i < 4; i++)
                {
                    batteryBars[i].color = i < activeBars
                        ? activeColor
                        : emptyColor;
                }
            }

            // Cập nhật số pin dự trữ
            int reserveCount = boundBattery.ReserveBatteryCount;

            if (reserveCount != lastReserveBatteryCount)
            {
                lastReserveBatteryCount = reserveCount;
                batteryReserveText.text = "x" + reserveCount;
            }
        }

        private void BuildBatteryHUD()
        {
            // Khung HUD pin, nằm phía trên HUD vũ khí
            batteryPanel = CreatePanel(
                "BatteryHUDPanel",
                transform,
                new Vector2(1f, 0f),
                new Vector2(-170f, 96f),
                new Vector2(300f, 46f),
                new Color(0.05f, 0.07f, 0.1f, 0.85f)
            );

            batteryPanel.GetComponent<Image>().raycastTarget = false;

            // Nhãn PIN
            GameObject labelPanel = CreatePanel(
                "BatteryLabelPanel",
                batteryPanel.transform,
                new Vector2(0f, 0.5f),
                new Vector2(38f, 0f),
                new Vector2(60f, 40f),
                Color.clear
            );

            labelPanel.GetComponent<Image>().raycastTarget = false;

            CreateText(
                "BatteryLabel",
                labelPanel.transform,
                "PIN",
                20,
                Color.white,
                TextAnchor.MiddleCenter
            );

            // Tạo 4 vạch năng lượng
            for (int i = 0; i < 4; i++)
            {
                GameObject bar = CreatePanel(
                    "BatteryBar_" + i,
                    batteryPanel.transform,
                    new Vector2(0f, 0.5f),
                    new Vector2(88f + i * 32f, 0f),
                    new Vector2(26f, 22f),
                    new Color(0.82f, 0.96f, 1f, 1f)
                );

                batteryBars[i] = bar.GetComponent<Image>();
                batteryBars[i].raycastTarget = false;
            }

            // Số lượng pin dự trữ
            GameObject reservePanel = CreatePanel(
                "BatteryReservePanel",
                batteryPanel.transform,
                new Vector2(1f, 0.5f),
                new Vector2(-40f, 0f),
                new Vector2(64f, 40f),
                Color.clear
            );

            reservePanel.GetComponent<Image>().raycastTarget = false;

            batteryReserveText = CreateText(
                "BatteryReserveText",
                reservePanel.transform,
                "x0",
                20,
                Color.white,
                TextAnchor.MiddleCenter
            );

            // Mặc định ẩn HUD
            batteryPanel.SetActive(false);
        }

        private void BuildTopRightActionBar()
        {
            bagIconTexture = GenerateBackpackIconTexture();

            // Nút ICON TÚI ĐỒ ở góc trên bên phải
            GameObject bagBtnObj = CreatePanel("Btn_InventoryHUD", transform, new Vector2(1f, 1f), new Vector2(-108f, -44f), new Vector2(180f, 56f), new Color(0.08f, 0.12f, 0.18f, 0.92f));
            Button bagBtn = bagBtnObj.AddComponent<Button>();
            bagBtn.onClick.AddListener(ToggleInventoryPopup);

            GameObject iconObj = new GameObject("BagIcon");
            iconObj.transform.SetParent(bagBtnObj.transform, false);
            RectTransform iconRt = iconObj.AddComponent<RectTransform>();
            iconRt.anchorMin = new Vector2(0f, 0.5f);
            iconRt.anchorMax = new Vector2(0f, 0.5f);
            iconRt.anchoredPosition = new Vector2(28f, 0f);
            iconRt.sizeDelta = new Vector2(34f, 34f);
            RawImage iconImg = iconObj.AddComponent<RawImage>();
            iconImg.texture = bagIconTexture;
            iconImg.raycastTarget = false;

            GameObject bagLabelObj = new GameObject("BagLabel");
            bagLabelObj.transform.SetParent(bagBtnObj.transform, false);
            RectTransform blRt = bagLabelObj.AddComponent<RectTransform>();
            blRt.anchorMin = Vector2.zero;
            blRt.anchorMax = Vector2.one;
            blRt.offsetMin = new Vector2(48f, 0f);
            blRt.offsetMax = new Vector2(-34f, 0f);
            Text bagLabel = bagLabelObj.AddComponent<Text>();
            bagLabel.font = defaultFont;
            bagLabel.text = "TÚI ĐỒ\n[Tab]";
            bagLabel.fontSize = 15;
            bagLabel.fontStyle = FontStyle.Bold;
            bagLabel.color = new Color(0.9f, 0.96f, 1f, 1f);
            bagLabel.alignment = TextAnchor.MiddleLeft;
            bagLabel.raycastTarget = false;

            // Badge số lượng vật phẩm trong túi
            GameObject badgeObj = CreatePanel("BagCountBadge", bagBtnObj.transform, new Vector2(1f, 0.5f), new Vector2(-20f, 0f), new Vector2(30f, 30f), new Color(0.16f, 0.62f, 0.45f, 1f));
            bagBadgeText = CreateText("BadgeText", badgeObj.transform, "0", 16, Color.white, TextAnchor.MiddleCenter);

            // Nút HƯỚNG DẪN [1 / F1] nằm cạnh trái nút Túi đồ
            GameObject helpBtnObj = CreatePanel("Btn_HelpHUD", transform, new Vector2(1f, 1f), new Vector2(-296f, -44f), new Vector2(174f, 56f), new Color(0.11f, 0.14f, 0.2f, 0.92f));
            Button helpBtn = helpBtnObj.AddComponent<Button>();
            helpBtn.onClick.AddListener(ToggleHelpPopup);

            GameObject qBadge = CreatePanel("HelpIconBadge", helpBtnObj.transform, new Vector2(0f, 0.5f), new Vector2(26f, 0f), new Vector2(30f, 30f), new Color(0.85f, 0.62f, 0.18f, 1f));
            CreateText("QMark", qBadge.transform, "?", 20, new Color(0.08f, 0.08f, 0.1f, 1f), TextAnchor.MiddleCenter);

            GameObject helpLabelObj = new GameObject("HelpLabel");
            helpLabelObj.transform.SetParent(helpBtnObj.transform, false);
            RectTransform hlRt = helpLabelObj.AddComponent<RectTransform>();
            hlRt.anchorMin = Vector2.zero;
            hlRt.anchorMax = Vector2.one;
            hlRt.offsetMin = new Vector2(46f, 0f);
            hlRt.offsetMax = new Vector2(-6f, 0f);
            Text helpLabel = helpLabelObj.AddComponent<Text>();
            helpLabel.font = defaultFont;
            helpLabel.text = "HƯỚNG DẪN\n[1 / F1]";
            helpLabel.fontSize = 15;
            helpLabel.fontStyle = FontStyle.Bold;
            helpLabel.color = new Color(1f, 0.94f, 0.72f, 1f);
            helpLabel.alignment = TextAnchor.MiddleLeft;
            helpLabel.raycastTarget = false;
        }

        private void BuildInventoryPopup()
        {
            inventoryPopupRoot = CreatePanel("InventoryPopup", transform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(640f, 560f), new Color(0.05f, 0.08f, 0.12f, 0.96f));

            GameObject titleBar = CreatePanel("TitleBar", inventoryPopupRoot.transform, new Vector2(0.5f, 1f), new Vector2(0f, -34f), new Vector2(600f, 44f), new Color(0.1f, 0.16f, 0.24f, 1f));
            CreateText("Title", titleBar.transform, "TÚI ĐỒ CÁ NHÂN — CHỌN VẬT PHẨM ĐỂ DÙNG / LẤY RA TAY", 19, new Color(0.85f, 0.97f, 1f, 1f), TextAnchor.MiddleCenter);

            GameObject emptyObj = CreatePanel("EmptyNotice", inventoryPopupRoot.transform, new Vector2(0.5f, 0.5f), new Vector2(0f, 15f), new Vector2(560f, 90f), new Color(0f, 0f, 0f, 0f));
            inventoryEmptyText = CreateText("EmptyText", emptyObj.transform, "Túi đồ đang trống!\nĐến gần đồ vật bấm [F] để nhặt, sau đó bấm [T] để cất vào túi.", 20, new Color(0.7f, 0.78f, 0.85f, 1f), TextAnchor.MiddleCenter);

            // Tạo sẵn 9 dòng slot tái sử dụng (Zero-GC, không Instantiate khi mở túi đồ)
            const int maxSlots = 9;
            for (int i = 0; i < maxSlots; i++)
            {
                int slotIdx = i;
                float yPos = 185f - i * 45f;
                GameObject slotObj = CreatePanel($"InvSlot_{i}", inventoryPopupRoot.transform, new Vector2(0.5f, 0.5f), new Vector2(0f, yPos), new Vector2(580f, 42f), new Color(0.13f, 0.19f, 0.27f, 1f));
                Button btn = slotObj.AddComponent<Button>();
                btn.onClick.AddListener(() => HandleInventorySlotClicked(slotIdx));

                Text lbl = CreateText("SlotLabel", slotObj.transform, string.Empty, 18, Color.white, TextAnchor.MiddleLeft);
                RectTransform rt = lbl.GetComponent<RectTransform>();
                rt.offsetMin = new Vector2(18f, 0f);
                rt.offsetMax = new Vector2(-14f, 0f);

                slotObj.SetActive(false);
                inventorySlotObjects.Add(slotObj);
                inventorySlotLabels.Add(lbl);
                inventorySlotItemIds.Add(string.Empty);
            }

            CreateButton(inventoryPopupRoot.transform, "ĐÓNG TÚI ĐỒ [Tab / ESC]", new Vector2(0f, -242f), new Vector2(280f, 44f), CloseAllOverlayPopups, new Color(0.45f, 0.16f, 0.16f, 1f));
            inventoryPopupRoot.SetActive(false);
        }

        private void BuildHelpPopup()
        {
            helpPopupRoot = CreatePanel("HelpGuidePopup", transform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(760f, 610f), new Color(0.05f, 0.08f, 0.12f, 0.96f));

            GameObject titleBar = CreatePanel("TitleBar", helpPopupRoot.transform, new Vector2(0.5f, 1f), new Vector2(0f, -34f), new Vector2(720f, 46f), new Color(0.14f, 0.18f, 0.24f, 1f));
            CreateText("Title", titleBar.transform, "HƯỚNG DẪN ĐIỀU KHIỂN — EVO-DNA", 22, new Color(1f, 0.92f, 0.5f, 1f), TextAnchor.MiddleCenter);

            string guideBody =
                "•  [W A S D]                 :  Di chuyển nhân vật\n" +
                "•  [Giữ Shift]               :  Chạy nhanh (Sprint)\n" +
                "•  [Giữ C hoặc Ctrl]      :  Đi khom / Rón rén giảm tiếng động\n" +
                "•  [Space]                    :  Nhảy (Jump)\n" +
                "•  [F]                           :  Mở / Đóng cửa  |  Trốn (Giường, Tủ, Ống kính)  |  Nhặt đồ\n" +
                "•  [Khi đang cầm đồ]     :  [T] Cất vào Túi đồ   |   [F] Đặt xuống   |   [G / Chuột Trái] Ném\n" +
                "•  [Q]  /  [V]                 :  Bật/Tắt Đèn pin | UV (sau nâng cấp)\n" +
                "•  [E]  /  [R]                 :  Rút/Cất Dao [E]   |   Rút/Cất Súng [R] (Chuột Trái bắn, Phải nạp)\n" +
                "•  [H]                           :  Dùng nhanh Hộp thuốc hồi máu (+45 HP)\n" +
                "•  [Tab hoặc I]             :  Mở / Đóng Túi Đồ góc trên phải\n" +
                "•  [1 / F1 hoặc ESC]        :  Mở / Đóng bảng Hướng Dẫn này";

            GameObject bodyBox = CreatePanel("GuideBody", helpPopupRoot.transform, new Vector2(0.5f, 0.5f), new Vector2(0f, 10f), new Vector2(700f, 445f), new Color(0.08f, 0.11f, 0.16f, 0.9f));
            Text bodyTxt = CreateText("BodyText", bodyBox.transform, guideBody, 20, new Color(0.92f, 0.96f, 1f, 1f), TextAnchor.MiddleLeft);
            bodyTxt.lineSpacing = 1.38f;
            RectTransform bRt = bodyTxt.GetComponent<RectTransform>();
            bRt.offsetMin = new Vector2(24f, 12f);
            bRt.offsetMax = new Vector2(-24f, -12f);

            CreateButton(helpPopupRoot.transform, "ĐÃ HIỂU — ĐÓNG [1 / F1 / ESC]", new Vector2(0f, -264f), new Vector2(320f, 46f), CloseAllOverlayPopups, new Color(0.15f, 0.45f, 0.28f, 1f));
            helpPopupRoot.SetActive(false);
        }

        private void BuildPasscodePopup()
        {
            passcodePopupRoot = CreatePanel("PasscodePopup", transform, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(380f, 480f), new Color(0.06f, 0.09f, 0.13f, 0.95f));

            GameObject titleObj = CreatePanel("TitleBar", passcodePopupRoot.transform, new Vector2(0.5f, 1f), new Vector2(0f, -32f), new Vector2(340f, 38f), new Color(0.1f, 0.16f, 0.24f, 1f));
            passcodeTitleText = CreateText("TitleText", titleObj.transform, "KHÓA ĐIỆN TỬ", 18, Color.white, TextAnchor.MiddleCenter);

            GameObject screenObj = CreatePanel("ScreenBox", passcodePopupRoot.transform, new Vector2(0.5f, 1f), new Vector2(0f, -92f), new Vector2(320f, 54f), new Color(0.02f, 0.04f, 0.06f, 1f));
            passcodeScreenText = CreateText("ScreenText", screenObj.transform, "_ _ _ _ _", 30, new Color(0.4f, 1f, 0.65f, 1f), TextAnchor.MiddleCenter);

            GameObject statusObj = CreatePanel("StatusBox", passcodePopupRoot.transform, new Vector2(0.5f, 1f), new Vector2(0f, -138f), new Vector2(340f, 28f), new Color(0f, 0f, 0f, 0f));
            passcodeStatusText = CreateText("StatusText", statusObj.transform, "NHẬP MẬT MÃ ĐỂ MỞ CỬA", 15, new Color(0.8f, 0.95f, 1f, 1f), TextAnchor.MiddleCenter);

            float startX = -102f;
            float startY = 48f;
            float stepX = 102f;
            float stepY = 62f;

            for (int num = 1; num <= 9; num++)
            {
                int row = (num - 1) / 3;
                int col = (num - 1) % 3;
                char digitChar = (char)('0' + num);
                CreateButton(passcodePopupRoot.transform, digitChar.ToString(), new Vector2(startX + col * stepX, startY - row * stepY), new Vector2(90f, 50f), () => onDigitClicked?.Invoke(digitChar), new Color(0.18f, 0.22f, 0.28f, 1f));
            }

            float row4Y = startY - 3 * stepY;
            CreateButton(passcodePopupRoot.transform, "XÓA", new Vector2(startX, row4Y), new Vector2(90f, 50f), () => onClearClicked?.Invoke(), new Color(0.45f, 0.2f, 0.2f, 1f));
            CreateButton(passcodePopupRoot.transform, "0", new Vector2(startX + stepX, row4Y), new Vector2(90f, 50f), () => onDigitClicked?.Invoke('0'), new Color(0.18f, 0.22f, 0.28f, 1f));
            CreateButton(passcodePopupRoot.transform, "MỞ", new Vector2(startX + 2 * stepX, row4Y), new Vector2(90f, 50f), () => onSubmitClicked?.Invoke(), new Color(0.15f, 0.45f, 0.28f, 1f));

            CreateButton(passcodePopupRoot.transform, "[ESC] ĐÓNG", new Vector2(0f, row4Y - 62f), new Vector2(300f, 42f), () => onCloseClicked?.Invoke(), new Color(0.25f, 0.25f, 0.3f, 1f));
            passcodePopupRoot.SetActive(false);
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
                    // Quai xách trên cùng
                    if (y >= 24 && y <= 28 && x >= 11 && x <= 20 && (y >= 27 || x <= 12 || x >= 19)) c = dark;
                    // Thân balo chính
                    if (y >= 4 && y <= 24 && x >= 6 && x <= 25) c = body;
                    // Viền tối
                    if ((y == 4 || y == 24) && x >= 6 && x <= 25) c = dark;
                    if ((x == 6 || x == 25) && y >= 4 && y <= 24) c = dark;
                    // Ngăn nắp trên
                    if (y >= 16 && y <= 17 && x >= 7 && x <= 24) c = dark;
                    // Túi nhỏ mặt trước
                    if (y >= 7 && y <= 13 && x >= 10 && x <= 21) c = dark;
                    // Khóa đồng màu vàng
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
            btn.onClick.AddListener(() => onClick?.Invoke());
            CreateText("Label", btnObj.transform, label, 18, Color.white, TextAnchor.MiddleCenter);
        }
    }
}
