using System.Collections;
using UnityEngine;
using EvoDNA.Audio;
using EvoDNA.Interaction;
using EvoDNA.Player;
using EvoDNA.Systems;
using EvoDNA.UI;

namespace EvoDNA.AI
{
    /// <summary>
    /// Sprint 4 - SB10: Cảnh kết thúc game.
    /// Khi Cửa Thoát Hiểm chính được mở (sau khi đã hạ Subject Zero và quẹt Thẻ Từ Cao Cấp),
    /// khóa điều khiển người chơi, phát chuỗi thông báo kết thúc + lời cảm ơn (dùng thông báo HUD có sẵn,
    /// không thêm UI mới), rồi quay về Main Menu.
    /// </summary>
    public class EscapeEndingController : MonoBehaviour
    {
        [SerializeField] private DoorController exitDoor;
        [Tooltip("Chờ cửa trượt mở hẳn rồi mới bắt đầu cảnh kết")]
        [SerializeField] private float startDelay = 1.2f;
        [SerializeField] private float returnToMenuDelay = 16f;

        public static event System.Action OnGameCompleted;

        private bool endingStarted;

        private void Update()
        {
            if (endingStarted || exitDoor == null) return;
            if (!DoorController.IsSubjectZeroDefeated) return;
            if (!exitDoor.IsOpen || !exitDoor.IsUnlocked) return;
            if (GameFlowManager.CurrentState != GameFlowState.Playing) return;

            endingStarted = true;
            StartCoroutine(EndingRoutine());
        }

        private IEnumerator EndingRoutine()
        {
            yield return new WaitForSeconds(startDelay);

            FirstPersonController player = FindFirstObjectByType<FirstPersonController>();
            if (player != null)
            {
                player.SetHiddenState(false, true);
            }

            if (AudioManager.HasInstance) AudioManager.Instance.SetBossMusic(false);
            QuestManager.Instance.CompleteQuest(BossActivationController.QuestEscape, "HOÀN THÀNH: Đã thoát khỏi phòng thí nghiệm", 3f);
            OnGameCompleted?.Invoke();

            GameHUDManager.Instance.ShowNotification("Cửa Thoát Hiểm mở ra... Ánh sáng bên ngoài tràn vào hành lang tối.", 4f);
            yield return new WaitForSeconds(4.2f);
            GameHUDManager.Instance.ShowNotification("Bạn đã thoát khỏi phòng thí nghiệm EVO-DNA. Nhưng mẫu DNA trong người bạn... vẫn đang tiến hóa.", 5f);
            yield return new WaitForSeconds(5.2f);
            GameHUDManager.Instance.ShowNotification("EVO-DNA — HẾT. Cảm ơn bạn đã chơi!", 5f);

            float remain = Mathf.Max(0f, returnToMenuDelay - startDelay - 9.4f);
            yield return new WaitForSeconds(remain);

            GameFlowManager.Instance.ReturnToMainMenu();
        }
    }
}
