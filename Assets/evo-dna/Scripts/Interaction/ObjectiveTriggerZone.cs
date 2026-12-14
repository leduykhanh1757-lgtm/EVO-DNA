using UnityEngine;
using EvoDNA.Player;
using EvoDNA.Systems;
using EvoDNA.UI;

namespace EvoDNA.Interaction
{
    /// <summary>
    /// Vùng kích hoạt nhiệm vụ theo khu vực (Zone Trigger):
    /// Đặt BoxCollider (IsTrigger) ở hành lang, cầu thang xuống Tầng Hầm hoặc cửa phòng mới.
    /// Chỉ khi nhân vật bước vào đúng vùng này (và thỏa điều kiện nếu có) thì nhiệm vụ mới hiện lên.
    /// </summary>
    [RequireComponent(typeof(BoxCollider))]
    public class ObjectiveTriggerZone : MonoBehaviour
    {
        [Header("Cài đặt Nhiệm Vụ")]
        [SerializeField] private string questId = "quest_basement_entry";
        [TextArea(2, 4)]
        [SerializeField] private string objectiveText = "XUỐNG TẦNG HẦM\n- Tiếp tục tiến xuống khu vực Tầng Hầm để tìm manh mối";
        [SerializeField] private string optionalNotification = "";

        [Header("Điều kiện kích hoạt")]
        [Tooltip("Để trống nếu không yêu cầu hoàn thành nhiệm vụ trước đó. VD: 'quest_restore_electric_door'")]
        [SerializeField] private string requiredCompletedQuestId = "";
        [Tooltip("Tích chọn nếu vùng này dùng để HOÀN THÀNH nhiệm vụ thay vì mở khóa nhiệm vụ mới")]
        [SerializeField] private bool completesQuestInstead = false;
        [SerializeField] private bool triggerOnce = true;

        private bool hasTriggered;

        public bool HasTriggered => hasTriggered;

        public void RestoreFromCheckpoint(bool savedTriggered)
        {
            hasTriggered = savedTriggered;
        }

        private void Awake()
        {
            BoxCollider bc = GetComponent<BoxCollider>();
            if (bc != null)
            {
                bc.isTrigger = true;
            }
        }

        private void OnTriggerEnter(Collider other)
        {
            if (triggerOnce && hasTriggered) return;
            if (other == null) return;

            bool isPlayer = other.CompareTag("Player") || other.GetComponentInParent<FirstPersonController>() != null;
            if (!isPlayer) return;

            if (!string.IsNullOrEmpty(requiredCompletedQuestId) &&
                !QuestManager.Instance.IsQuestCompleted(requiredCompletedQuestId))
            {
                return;
            }

            hasTriggered = true;

            if (completesQuestInstead)
            {
                QuestManager.Instance.CompleteQuest(questId, objectiveText, 2.5f);
            }
            else
            {
                QuestManager.Instance.ActivateOrUpdateQuest(questId, objectiveText);
            }

            if (!string.IsNullOrEmpty(optionalNotification))
            {
                GameHUDManager.Instance.ShowNotification(optionalNotification, 3.0f);
            }
        }
    }
}
