using UnityEngine;
using EvoDNA.Audio;
using EvoDNA.Player;
using EvoDNA.Systems;
using EvoDNA.UI;

namespace EvoDNA.Interaction
{
    public enum ServerNodeRole
    {
        YellowStorage = 0,          // Bước 1: Tủ Vàng (Hệ thống Lưu trữ)
        BlueNetwork = 1,            // Bước 2: Tủ Xanh (Hệ thống Mạng)
        RedAuth = 2,                // Bước 3: Tủ Đỏ (Hệ thống Xác thực)
        CardActivatorTerminal = 3   // Trạm kích hoạt Thẻ Từ Cao Cấp (5 giây -> CP6)
    }

    /// <summary>
    /// Điều phối Câu đố Phòng Server (CĐ7 - Sprint 3.5):
    /// - Bật 3 tủ Server đúng thứ tự: Vàng (Lưu trữ) -> Xanh (Mạng) -> Đỏ (Xác thực).
    /// - Sai thứ tự: reset cả 3 tủ, hú còi báo động bán kính 20m hút quái xung quanh.
    /// - Đúng thứ tự: mở Trạm Kích Hoạt Thẻ Từ Cao Cấp (chờ 5 giây -> đổi thành Thẻ Từ Cao Cấp Đã Kích Hoạt + lưu CP6).
    /// </summary>
    public class ServerPuzzleController : MonoBehaviour
    {
        public const string MasterCardInactiveId = "keycard_master_inactive";
        public const string MasterCardActiveId = "keycard_master_active";
        public const string MasterCardActiveDisplayName = "Thẻ Từ Cao Cấp (Đã Kích Hoạt)";

        [Header("CĐ7 - Cài đặt Phòng Server")]
        [SerializeField] private float wrongOrderAlarmRadius = 20f;
        [SerializeField] private float wrongOrderAlarmSeconds = 8f;
        [SerializeField] private float cardActivationDuration = 5.0f;
        [SerializeField] private ServerRackInteractable[] managedNodes;

        private int currentStepIndex;
        private bool isSequenceSolved;
        private bool isActivatingCard;
        private bool isCardActivated;
        private float activationElapsed;
        private float errorFlashTimer;
        private GameObject activatingInteractor;

        public int CurrentStepIndex => currentStepIndex;
        public bool IsSequenceSolved => isSequenceSolved;
        public bool IsCardActivated => isCardActivated;
        public bool IsActivatingCard => isActivatingCard;

        public void RegisterManagedNodes(ServerRackInteractable[] nodes)
        {
            managedNodes = nodes;
            RefreshAllNodeVisuals();
        }

        private void Awake()
        {
            if (managedNodes == null || managedNodes.Length == 0)
            {
                managedNodes = GetComponentsInChildren<ServerRackInteractable>(true);
            }
            for (int i = 0; i < managedNodes.Length; i++)
            {
                if (managedNodes[i] != null)
                {
                    managedNodes[i].BindController(this);
                }
            }
            RefreshAllNodeVisuals();
        }

        private void Update()
        {
            if (GameFlowManager.IsGameplayBlocked) return;

            if (errorFlashTimer > 0f)
            {
                errorFlashTimer -= Time.deltaTime;
                if (errorFlashTimer <= 0f)
                {
                    RefreshAllNodeVisuals();
                }
            }

            if (!isActivatingCard) return;

            activationElapsed += Time.deltaTime;
            float progress = Mathf.Clamp01(activationElapsed / Mathf.Max(0.5f, cardActivationDuration));

            if (GameHUDManager.HasInstance)
            {
                float remain = Mathf.Max(0f, cardActivationDuration - activationElapsed);
                GameHUDManager.Instance.SetActionProgress(
                    true,
                    $"Đang kích hoạt Thẻ Từ Cao Cấp... ({remain:0.0}s)",
                    progress);
            }

            if (activationElapsed >= cardActivationDuration)
            {
                CompleteCardActivation();
            }
        }

        public bool IsRackAlreadyEnabled(ServerNodeRole role)
        {
            if (role == ServerNodeRole.CardActivatorTerminal) return isCardActivated;
            if (isSequenceSolved) return true;
            return (int)role < currentStepIndex;
        }

        public void HandleRackInteract(ServerNodeRole role, Vector3 rackPosition, GameObject interactor)
        {
            if (role == ServerNodeRole.CardActivatorTerminal)
            {
                HandleCardActivatorInteract(rackPosition, interactor);
                return;
            }

            if (isSequenceSolved)
            {
                if (GameHUDManager.HasInstance)
                {
                    GameHUDManager.Instance.ShowNotification(
                        isCardActivated
                            ? "Hệ thống Server đã kích hoạt xong Thẻ Từ Cao Cấp."
                            : "3 tủ Server đã đồng bộ! Hãy đến Trạm Kích Hoạt để nạp Thẻ Từ Cao Cấp (5 giây).",
                        2.5f);
                }
                return;
            }

            int expectedStep = currentStepIndex;
            int pressedStep = (int)role;

            if (pressedStep < expectedStep)
            {
                if (GameHUDManager.HasInstance)
                {
                    GameHUDManager.Instance.ShowNotification("Tủ Server này đã được bật.", 1.5f);
                }
                return;
            }

            if (pressedStep == expectedStep)
            {
                currentStepIndex++;
                if (AudioManager.HasInstance)
                {
                    AudioManager.Instance.PlayFusePlace(rackPosition);
                    AudioManager.Instance.PlayKeypadBeep();
                }

                if (currentStepIndex >= 3)
                {
                    isSequenceSolved = true;
                    if (AudioManager.HasInstance)
                    {
                        AudioManager.Instance.PlayKeypadGranted();
                    }
                    QuestManager.Instance.OnServerSequenceSolved();
                    if (GameHUDManager.HasInstance)
                    {
                        GameHUDManager.Instance.ShowNotification(
                            "ĐỒNG BỘ 3 TỦ SERVER THÀNH CÔNG (Vàng -> Xanh -> Đỏ)! Hãy bấm [E] tại Trạm Kích Hoạt để kích hoạt Thẻ Từ Cao Cấp (5 giây).",
                            4.0f);
                    }
                }
                else
                {
                    string nextHint = currentStepIndex == 1
                        ? "Đã bật Tủ VÀNG (Lưu trữ) [1/3]. Tiếp theo: Tủ XANH (Mạng)!"
                        : "Đã bật Tủ XANH (Mạng) [2/3]. Cuối cùng: Tủ ĐỎ (Xác thực)!";
                    QuestManager.Instance.OnServerRackStepProgress(currentStepIndex);
                    if (GameHUDManager.HasInstance)
                    {
                        GameHUDManager.Instance.ShowNotification(nextHint, 2.6f);
                    }
                }

                RefreshAllNodeVisuals();
            }
            else
            {
                // Sai thứ tự -> Reset toàn bộ + Còi báo động bán kính 20m (GDD 3.5)
                currentStepIndex = 0;
                errorFlashTimer = 1.6f;

                if (AudioManager.HasInstance)
                {
                    AudioManager.Instance.PlayKeypadDenied();
                    AudioManager.Instance.PlayKeypadAlarm3D(rackPosition, wrongOrderAlarmSeconds);
                }
                GameEvents.RaiseNoiseEmitted(rackPosition, wrongOrderAlarmRadius);

                if (GameHUDManager.HasInstance)
                {
                    GameHUDManager.Instance.ShowNotification(
                        $"SAI THỨ TỰ KHỞI ĐỘNG SERVER! Còi báo động vang lên (bán kính {wrongOrderAlarmRadius:0}m) — Phải bật đúng: VÀNG -> XANH -> ĐỎ!",
                        4.0f);
                }

                FlashErrorOnAllNodes();
            }
        }

        private void HandleCardActivatorInteract(Vector3 terminalPos, GameObject interactor)
        {
            if (isCardActivated)
            {
                if (GameHUDManager.HasInstance)
                {
                    GameHUDManager.Instance.ShowNotification("Thẻ Từ Cao Cấp đã được kích hoạt! Hãy quay xuống Tầng hầm để tới Cửa Thoát Hiểm chính.", 3.2f);
                }
                return;
            }

            if (isActivatingCard)
            {
                return;
            }

            if (!isSequenceSolved)
            {
                if (AudioManager.HasInstance) AudioManager.Instance.PlayDoorLocked(terminalPos);
                QuestManager.Instance.OnServerRackStepProgress(currentStepIndex);
                if (GameHUDManager.HasInstance)
                {
                    GameHUDManager.Instance.ShowNotification(
                        "Trạm kích hoạt chưa có nguồn đồng bộ! Hãy bật đúng thứ tự 3 tủ Server: VÀNG (Lưu trữ) -> XANH (Mạng) -> ĐỎ (Xác thực).",
                        3.5f);
                }
                return;
            }

            InventoryManager inv = interactor != null ? interactor.GetComponent<InventoryManager>() : FindFirstObjectByType<InventoryManager>();
            if (inv != null && inv.HasItem(MasterCardActiveId))
            {
                isCardActivated = true;
                RefreshAllNodeVisuals();
                return;
            }

            if (inv == null || !inv.HasItem(MasterCardInactiveId))
            {
                if (AudioManager.HasInstance) AudioManager.Instance.PlayKeypadDenied();
                if (GameHUDManager.HasInstance)
                {
                    GameHUDManager.Instance.ShowNotification(
                        "Chưa có Thẻ Từ Cao Cấp! Hãy vào Phòng Giám Đốc (CĐ6) lấy Thẻ Từ Cao Cấp (Chưa Kích Hoạt).",
                        3.5f);
                }
                return;
            }

            activatingInteractor = interactor;
            isActivatingCard = true;
            activationElapsed = 0f;

            if (AudioManager.HasInstance)
            {
                AudioManager.Instance.PlayKeypadBeep();
            }
            // Máy kích hoạt phát ra tiếng ồn nhẹ 10m tạo kịch tính trong 5 giây chờ
            GameEvents.RaiseNoiseEmitted(terminalPos, 10f);

            if (GameHUDManager.HasInstance)
            {
                GameHUDManager.Instance.ShowNotification("Đang đồng bộ & kích hoạt Thẻ Từ Cao Cấp (5 giây)...", 2.4f);
            }
            RefreshAllNodeVisuals();
        }

        private void CompleteCardActivation()
        {
            isActivatingCard = false;
            isCardActivated = true;
            activationElapsed = cardActivationDuration;

            if (GameHUDManager.HasInstance)
            {
                GameHUDManager.Instance.SetActionProgress(false, string.Empty, 0f);
            }

            FirstPersonController player = activatingInteractor != null
                ? activatingInteractor.GetComponent<FirstPersonController>()
                : FindFirstObjectByType<FirstPersonController>();

            InventoryManager inv = player != null ? player.GetComponent<InventoryManager>() : FindFirstObjectByType<InventoryManager>();
            if (inv != null)
            {
                inv.ReplaceItem(MasterCardInactiveId, MasterCardActiveId, MasterCardActiveDisplayName, ItemCategory.Keycard);
            }

            if (AudioManager.HasInstance)
            {
                AudioManager.Instance.PlayKeypadGranted();
                AudioManager.Instance.PlayIntercomChime();
            }

            QuestManager.Instance.OnMasterKeycardActivated();

            if (player != null)
            {
                PlayerHealth ph = player.GetComponent<PlayerHealth>();
                if (ph != null)
                {
                    ph.SaveCheckpoint(
                        player.transform.position,
                        player.transform.rotation,
                        "CP6 - Kích Hoạt Thẻ Từ Cao Cấp (Phòng Server)",
                        notify: false);
                }
            }

            if (GameHUDManager.HasInstance)
            {
                GameHUDManager.Instance.ShowNotification(
                    "ĐÃ KÍCH HOẠT THẺ TỪ CAO CẤP (Đã lưu Checkpoint CP6)! Hãy quay xuống Tầng hầm tiến về Cửa Thoát Hiểm chính.",
                    4.5f);
            }

            RefreshAllNodeVisuals();
        }

        public void RestoreFromCheckpoint(int savedStep, bool savedSolved, bool savedActivated)
        {
            currentStepIndex = Mathf.Clamp(savedStep, 0, 3);
            isSequenceSolved = savedSolved;
            isCardActivated = savedActivated;
            isActivatingCard = false;
            activationElapsed = 0f;
            errorFlashTimer = 0f;

            if (GameHUDManager.HasInstance)
            {
                GameHUDManager.Instance.SetActionProgress(false, string.Empty, 0f);
            }

            RefreshAllNodeVisuals();
        }

        private void RefreshAllNodeVisuals()
        {
            if (managedNodes == null) return;
            for (int i = 0; i < managedNodes.Length; i++)
            {
                if (managedNodes[i] != null)
                {
                    managedNodes[i].RefreshVisual(isErrorFlash: false);
                }
            }
        }

        private void FlashErrorOnAllNodes()
        {
            if (managedNodes == null) return;
            for (int i = 0; i < managedNodes.Length; i++)
            {
                if (managedNodes[i] != null)
                {
                    managedNodes[i].RefreshVisual(isErrorFlash: true);
                }
            }
        }
    }
}
