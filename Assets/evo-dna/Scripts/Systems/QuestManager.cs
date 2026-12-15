using System;
using System.Collections.Generic;
using UnityEngine;
using EvoDNA.Audio;
using EvoDNA.UI;

namespace EvoDNA.Systems
{
    public enum QuestState
    {
        Locked = 0,
        Active = 1,
        Completed = 2
    }

    /// <summary>
    /// Hệ thống quản lý nhiệm vụ theo điều kiện khám phá (Discovery-Based):
    /// - Mặc định lúc đầu không hiện nhiệm vụ sẵn (giữ màn hình trống tạo kịch tính kinh dị).
    /// - Chỉ mở khóa nhiệm vụ khi nhân vật chạm trở ngại, nhặt/đọc manh mối hoặc đi vào vùng kích hoạt.
    /// - Khi hoàn thành sẽ báo màu xanh trong 2.5 giây rồi tự ẩn sạch thanh nhiệm vụ góc trên trái.
    /// </summary>
    public class QuestManager : MonoBehaviour
    {
        public const string QuestEscapeStartRoom = "quest_escape_start_room";
        public const string QuestRestoreElectricDoor = "quest_restore_electric_door";
        public const string QuestFloor2ArchiveAccess = "quest_floor2_archive_access";
        public const string QuestFloor2DirectorCode = "quest_floor2_director_code";
        public const string QuestFloor2ServerLockdown = "quest_floor2_server_lockdown";
        public const string QuestFloor2ServerActivation = "quest_floor2_server_activation";

        private static QuestManager instance;

        public static QuestManager Instance
        {
            get
            {
                if (instance == null)
                {
                    instance = FindFirstObjectByType<QuestManager>();
                    if (instance == null)
                    {
                        GameObject go = new GameObject("EvoDNA_QuestManager");
                        instance = go.AddComponent<QuestManager>();
                    }
                }
                return instance;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            instance = null;
        }

        private readonly Dictionary<string, QuestState> questStates = new Dictionary<string, QuestState>(StringComparer.OrdinalIgnoreCase);
        private string currentVisibleQuestId = string.Empty;
        private string currentVisibleObjectiveText = string.Empty;
        private bool introHintShown;

        public void CaptureCheckpointState(out Dictionary<string, QuestState> savedStates, out string savedVisibleId, out string savedObjectiveText)
        {
            savedStates = new Dictionary<string, QuestState>(questStates, StringComparer.OrdinalIgnoreCase);
            savedVisibleId = currentVisibleQuestId;
            savedObjectiveText = currentVisibleObjectiveText;
        }

        public void RestoreCheckpointState(Dictionary<string, QuestState> savedStates, string savedVisibleId, string savedObjectiveText)
        {
            questStates.Clear();
            if (savedStates != null)
            {
                foreach (KeyValuePair<string, QuestState> kv in savedStates)
                {
                    questStates[kv.Key] = kv.Value;
                }
            }

            currentVisibleQuestId = savedVisibleId ?? string.Empty;
            currentVisibleObjectiveText = savedObjectiveText ?? string.Empty;

            if (!string.IsNullOrEmpty(currentVisibleQuestId) && !string.IsNullOrEmpty(currentVisibleObjectiveText))
            {
                GameHUDManager.Instance.SetObjectiveText(currentVisibleObjectiveText);
            }
            else
            {
                GameHUDManager.Instance.ClearObjectiveImmediate();
            }
        }

        private void Awake()
        {
            if (instance != null && instance != this)
            {
                Destroy(gameObject);
                return;
            }
            instance = this;
        }

        private void Start()
        {
            // Đảm bảo thanh nhiệm vụ góc trên trái ẩn lúc mới tỉnh dậy
            GameHUDManager.Instance.ClearObjectiveImmediate();

            if (!introHintShown && !GameFlowManager.IsGameplayBlocked)
            {
                introHintShown = true;
                GameHUDManager.Instance.ShowNotification("Mình đang ở đâu thế này... Phải kiểm tra xung quanh và tìm lối thoát.", 3.6f);
            }
        }

        public QuestState GetQuestState(string questId)
        {
            if (string.IsNullOrEmpty(questId)) return QuestState.Locked;
            return questStates.TryGetValue(questId, out QuestState state) ? state : QuestState.Locked;
        }

        public bool IsQuestCompleted(string questId)
        {
            return GetQuestState(questId) == QuestState.Completed;
        }

        /// <summary>
        /// Mở khóa hoặc cập nhật nội dung một nhiệm vụ nếu nó chưa hoàn thành.
        /// </summary>
        public void ActivateOrUpdateQuest(string questId, string objectiveDisplayText)
        {
            if (string.IsNullOrEmpty(questId)) return;
            if (IsQuestCompleted(questId)) return;

            questStates[questId] = QuestState.Active;
            currentVisibleQuestId = questId;
            currentVisibleObjectiveText = objectiveDisplayText;
            AudioManager.Instance.PlayUiObjective();
            GameHUDManager.Instance.SetObjectiveText(objectiveDisplayText);
        }

        /// <summary>
        /// Đánh dấu hoàn thành nhiệm vụ: hiện thông báo hoàn thành màu xanh trên thanh nhiệm vụ rồi tự biến mất.
        /// </summary>
        public void CompleteQuest(string questId, string completedBannerText, float hideDelaySeconds = 2.5f)
        {
            if (string.IsNullOrEmpty(questId)) return;
            if (IsQuestCompleted(questId)) return;

            questStates[questId] = QuestState.Completed;

            if (string.Equals(currentVisibleQuestId, questId, StringComparison.OrdinalIgnoreCase) ||
                !string.IsNullOrEmpty(completedBannerText))
            {
                currentVisibleQuestId = string.Empty;
                currentVisibleObjectiveText = string.Empty;
                AudioManager.Instance.PlayUiObjective();
                GameHUDManager.Instance.CompleteAndHideObjective(completedBannerText, hideDelaySeconds);
            }
        }

        // =====================================================================
        // CÁC ĐIỀU KIỆN KÍCH HOẠT NHIỆM VỤ TẦNG 1 (EVO-DNA)
        // =====================================================================

        /// <summary>
        /// Trigger 1: Người chơi thử mở cửa phòng khởi đầu và phát hiện cửa khóa mật mã.
        /// </summary>
        public void OnDiscoveredStartRoomPasscodeLock()
        {
            if (IsQuestCompleted(QuestEscapeStartRoom)) return;

            ActivateOrUpdateQuest(
                QuestEscapeStartRoom,
                "THOÁT KHỎI PHÒNG KHỞI ĐẦU\n- Quan sát căn phòng để tìm mật mã 5 chữ số mở khóa cửa");
        }

        /// <summary>
        /// Hoàn thành NV1: Mở được cửa mật mã 97805 -> Hiện hoàn thành rồi tự ẩn để người chơi tự khám phá Tầng 1.
        /// </summary>
        public void OnStartRoomUnlocked()
        {
            CompleteQuest(
                QuestEscapeStartRoom,
                "HOÀN THÀNH: Đã mở khóa cửa phòng khởi đầu",
                2.5f);
        }

        /// <summary>
        /// Trigger 2A: Người chơi chạm vào Cửa Điện mất nguồn khi chưa có Hộp Cầu Chì.
        /// </summary>
        public void OnDiscoveredLockedElectricDoor(bool alreadyHasFuse)
        {
            if (IsQuestCompleted(QuestRestoreElectricDoor)) return;

            if (alreadyHasFuse)
            {
                ActivateOrUpdateQuest(
                    QuestRestoreElectricDoor,
                    "KHÔI PHỤC NGUỒN CỬA ĐIỆN\n- Gắn Hộp Cầu Chì vào Cửa Điện và giải đố nối mạch màu");
            }
            else
            {
                ActivateOrUpdateQuest(
                    QuestRestoreElectricDoor,
                    "KHÔI PHỤC NGUỒN CỬA ĐIỆN\n- Tìm Hộp Cầu Chì ở Tầng 1 để nối lại mạch cho Cửa Điện");
            }
        }

        /// <summary>
        /// Trigger 2B: Người chơi đọc dữ liệu trên USB trong Túi đồ.
        /// </summary>
        public void OnReadUsbClue(bool alreadyHasFuse)
        {
            if (IsQuestCompleted(QuestRestoreElectricDoor)) return;

            if (alreadyHasFuse)
            {
                ActivateOrUpdateQuest(
                    QuestRestoreElectricDoor,
                    "MANH MỐI TỪ USB\n- Mang Hộp Cầu Chì tới Cửa Điện Tầng 1 để nối mạch");
            }
            else
            {
                ActivateOrUpdateQuest(
                    QuestRestoreElectricDoor,
                    "MANH MỐI TỪ USB\n- Tìm Hộp Cầu Chì ở Tầng 1 để cấp điện cho hệ thống Electric Door");
            }
        }

        /// <summary>
        /// Trigger 2C: Người chơi nhặt được Hộp Cầu Chì trên Tầng 1.
        /// </summary>
        public void OnPickedUpFuseBox()
        {
            if (IsQuestCompleted(QuestRestoreElectricDoor)) return;

            ActivateOrUpdateQuest(
                QuestRestoreElectricDoor,
                "ĐÃ CÓ HỘP CẦU CHÌ\n- Tìm Cửa Điện (Electric Door) ở Tầng 1, bấm [E] gắn và nối mạch màu");
        }

        /// <summary>
        /// Hoàn thành NV2: Mở khóa Cửa Điện xong -> Hiện hoàn thành 2.5s rồi biến mất hoàn toàn.
        /// </summary>
        public void OnElectricDoorRestored()
        {
            CompleteQuest(
                QuestRestoreElectricDoor,
                "HOÀN THÀNH: Cửa Điện Tầng 1 đã hoạt động",
                2.5f);
        }

        // =====================================================================
        // CÁC ĐIỀU KIỆN KÍCH HOẠT NHIỆM VỤ TẦNG 2 — SPRINT 3 (CĐ4 - CĐ7)
        // =====================================================================

        public void OnUsedSecurityCameras()
        {
            if (IsQuestCompleted(QuestFloor2ArchiveAccess)) return;
            ActivateOrUpdateQuest(
                QuestFloor2ArchiveAccess,
                "PHÒNG AN NINH TẦNG 2 (CĐ4)\n- Quan sát vị trí quái trên Camera và tìm Thẻ Từ Phòng Lưu Trữ");
        }

        public void OnDiscoveredArchiveKeycardDoor()
        {
            if (IsQuestCompleted(QuestFloor2ArchiveAccess)) return;
            ActivateOrUpdateQuest(
                QuestFloor2ArchiveAccess,
                "MỞ PHÒNG LƯU TRỮ HỒ SƠ (CĐ4)\n- Tìm Thẻ Từ Phòng Lưu Trữ trong Phòng An Ninh (SR2)");
        }

        public void OnItemPickedUp(string itemId)
        {
            if (string.IsNullOrEmpty(itemId)) return;

            if (string.Equals(itemId, "keycard_archive", StringComparison.OrdinalIgnoreCase))
            {
                CompleteQuest(QuestFloor2ArchiveAccess, "HOÀN THÀNH: Đã có Thẻ Từ Phòng Lưu Trữ", 2.2f);
                if (!IsQuestCompleted(QuestFloor2DirectorCode))
                {
                    ActivateOrUpdateQuest(
                        QuestFloor2DirectorCode,
                        "TÌM MẬT MÃ PHÒNG GIÁM ĐỐC (CĐ5)\n- Mở Phòng Lưu Trữ và thu thập 3 Hồ sơ mẫu vật (E-07, E-03, E-00)");
                }
            }
            else if (string.Equals(itemId, "keycard_master_inactive", StringComparison.OrdinalIgnoreCase))
            {
                if (!IsQuestCompleted(QuestFloor2ServerActivation))
                {
                    ActivateOrUpdateQuest(
                        QuestFloor2ServerLockdown,
                        "PHÒNG GIÁM ĐỐC (CĐ6)\n- Đã lấy Thẻ Từ Cao Cấp (Chưa kích hoạt)\n- Bấm nút Gỡ Phong Tỏa Phòng Server rồi sang Phòng Server (CĐ7)");
                }
            }
        }

        public void OnDocumentRead(string docId, InventoryManager inv)
        {
            if (string.IsNullOrEmpty(docId)) return;

            if (string.Equals(docId, "doc_archive_e07", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(docId, "doc_archive_e03", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(docId, "doc_archive_e00", StringComparison.OrdinalIgnoreCase))
            {
                if (IsQuestCompleted(QuestFloor2DirectorCode)) return;

                int foundCount = 0;
                if (inv != null)
                {
                    if (inv.HasDocument("doc_archive_e07")) foundCount++;
                    if (inv.HasDocument("doc_archive_e03")) foundCount++;
                    if (inv.HasDocument("doc_archive_e00")) foundCount++;
                }
                else
                {
                    foundCount = 1;
                }

                if (foundCount >= 3)
                {
                    ActivateOrUpdateQuest(
                        QuestFloor2DirectorCode,
                        "MẬT MÃ PHÒNG GIÁM ĐỐC (3/3 HỒ SƠ)\n- Ghép E-07 -> E-03 -> E-00 thành mã 070300 để mở Phòng Giám Đốc");
                }
                else
                {
                    ActivateOrUpdateQuest(
                        QuestFloor2DirectorCode,
                        $"TÌM HỒ SƠ PHÒNG LƯU TRỮ ({foundCount}/3)\n- Thu thập đủ 3 hồ sơ E-07, E-03, E-00 để ghép mật mã Phòng Giám Đốc");
                }
            }
            else if (string.Equals(docId, "doc_director_blackwood_truth", StringComparison.OrdinalIgnoreCase))
            {
                if (!IsQuestCompleted(QuestFloor2ServerLockdown))
                {
                    ActivateOrUpdateQuest(
                        QuestFloor2ServerLockdown,
                        "SỰ THẬT VỀ BLACKWOOD (CĐ6)\n- Lấy Thẻ Từ Cao Cấp và bấm nút Gỡ Phong Tỏa Phòng Server");
                }
            }
        }

        public void OnDiscoveredDirectorPasscodeDoor()
        {
            if (IsQuestCompleted(QuestFloor2DirectorCode)) return;
            ActivateOrUpdateQuest(
                QuestFloor2DirectorCode,
                "CỬA PHÒNG GIÁM ĐỐC KHÓA MẬT MÃ (CĐ5)\n- Tìm 3 hồ sơ mẫu vật (E-07, E-03, E-00) trong Phòng Lưu Trữ");
        }

        public void OnDirectorOfficeUnlocked()
        {
            CompleteQuest(QuestFloor2DirectorCode, "HOÀN THÀNH: Đã mở khóa Phòng Giám Đốc (070300)", 2.5f);
        }

        public void OnDiscoveredServerLockdownDoor()
        {
            if (IsQuestCompleted(QuestFloor2ServerLockdown)) return;
            ActivateOrUpdateQuest(
                QuestFloor2ServerLockdown,
                "PHÒNG SERVER BỊ PHONG TỎA (CĐ6)\n- Vào Phòng Giám Đốc bấm nút Gỡ Phong Tỏa Phòng Server");
        }

        public void OnServerLockdownLifted()
        {
            CompleteQuest(QuestFloor2ServerLockdown, "HOÀN THÀNH: Đã gỡ phong tỏa Phòng Server", 2.2f);
            if (!IsQuestCompleted(QuestFloor2ServerActivation))
            {
                ActivateOrUpdateQuest(
                    QuestFloor2ServerActivation,
                    "KÍCH HOẠT THẺ TỪ CAO CẤP (CĐ7)\n- Bật 3 tủ Server đúng thứ tự: VÀNG -> XANH -> ĐỎ rồi kích hoạt Thẻ (5s)");
            }
        }

        public void OnServerRackStepProgress(int enabledCount)
        {
            if (IsQuestCompleted(QuestFloor2ServerActivation)) return;
            ActivateOrUpdateQuest(
                QuestFloor2ServerActivation,
                $"KHỞI ĐỘNG HỆ THỐNG SERVER ({enabledCount}/3)\n- Bật đúng thứ tự: VÀNG (Lưu trữ) -> XANH (Mạng) -> ĐỎ (Xác thực)");
        }

        public void OnServerSequenceSolved()
        {
            if (IsQuestCompleted(QuestFloor2ServerActivation)) return;
            ActivateOrUpdateQuest(
                QuestFloor2ServerActivation,
                "SERVER ĐÃ ĐỒNG BỘ (3/3)\n- Đến Trạm Kích Hoạt trong Phòng Server để nạp Thẻ Từ Cao Cấp (5 giây)");
        }

        public void OnMasterKeycardActivated()
        {
            CompleteQuest(
                QuestFloor2ServerActivation,
                "HOÀN THÀNH: Thẻ Từ Cao Cấp đã kích hoạt (CP6) — Tiến xuống Tầng hầm tới Cửa Thoát Hiểm",
                3.5f);
        }
    }
}
