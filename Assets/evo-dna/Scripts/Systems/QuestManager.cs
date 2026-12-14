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
    }
}
