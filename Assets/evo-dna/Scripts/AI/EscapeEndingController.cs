using System.Collections;
using UnityEngine;
using EvoDNA.Audio;
using EvoDNA.Interaction;
using EvoDNA.Player;
using EvoDNA.Systems;

namespace EvoDNA.AI
{
    /// <summary>
    /// Sprint 4 - SB10: Kết thúc game.
    /// Khi Cửa Thoát Hiểm chính được mở (sau khi đã hạ Subject Zero và quẹt Thẻ Từ Cao Cấp):
    /// khóa điều khiển người chơi, tắt nhạc trùm, hoàn thành nhiệm vụ thoát hiểm rồi phát sự kiện OnGameCompleted.
    /// Phần hình ảnh kết thúc (cutscene) do nhóm làm riêng - cutscene đăng ký OnGameCompleted để bắt đầu.
    /// Không còn màn chữ kết / Credits. Nếu chưa có cutscene nào đăng ký OnGameCompleted,
    /// tự quay về Main Menu sau noCutsceneReturnDelay giây để người chơi không bị kẹt.
    /// </summary>
    public class EscapeEndingController : MonoBehaviour
    {
        [SerializeField] private DoorController exitDoor;
        [Tooltip("Chờ cửa trượt mở hẳn rồi mới bắt đầu cảnh kết")]
        [SerializeField] private float startDelay = 1.2f;
        [Tooltip("Khi CHƯA có cutscene kết thúc: chờ bấy nhiêu giây rồi về Main Menu")]
        [SerializeField] private float noCutsceneReturnDelay = 3f;

        /// <summary>Phát khi người chơi thoát qua Cửa Thoát Hiểm - dùng để bắt đầu cutscene kết thúc.</summary>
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
            bool hasCutscene = OnGameCompleted != null;
            OnGameCompleted?.Invoke();

            // Chưa có cutscene kết thúc -> về Main Menu (không hiện Credits)
            if (!hasCutscene)
            {
                yield return new WaitForSeconds(noCutsceneReturnDelay);
                GameFlowManager.Instance.ReturnToMainMenu();
            }
        }
    }
}
