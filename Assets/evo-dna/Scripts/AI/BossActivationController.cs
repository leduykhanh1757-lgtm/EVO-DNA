using System.Collections;
using UnityEngine;
using EvoDNA.Interaction;
using EvoDNA.Player;
using EvoDNA.Systems;
using EvoDNA.UI;

namespace EvoDNA.AI
{
    /// <summary>
    /// Sprint 4: Giữ Trùm Subject Zero ẩn từ đầu game, chỉ bật khi người chơi hoàn thành Tầng 2
    /// (kích hoạt Thẻ Từ Cao Cấp ở Phòng Server, ngay trước khi lưu CP6).
    /// - SB9 / CP7: lần đầu người chơi xuống Tầng hầm sau khi Trùm xuất hiện -> lưu CP7 + giới thiệu trận đánh.
    /// - Hạ Trùm: bật cờ DoorController.IsSubjectZeroDefeated (mở khóa Cửa Thoát Hiểm) + lưu CP8.
    /// Đặt script này trên một object luôn bật trong Scene (không đặt trên chính Trùm vì Trùm bị tắt sẵn).
    /// Khi tải Save / quay lại Checkpoint, trạng thái Trùm đồng bộ theo trạng thái "Đã kích hoạt Thẻ Từ Cao Cấp"
    /// của Phòng Server và cờ "Đã hạ Subject Zero" (đã được SaveManager / Checkpoint khôi phục).
    /// </summary>
    public class BossActivationController : MonoBehaviour
    {
        public const string QuestBossFight = "quest_sprint4_subject_zero";
        public const string QuestEscape = "quest_sprint4_escape";
        public const string Cp7Label = "CP7 - Đối Đầu Subject Zero";
        public const string Cp8Label = "CP8 - Đã Hạ Subject Zero";

        [SerializeField] private GameObject boss;

        [Header("SB9 / CP7 - Vào Tầng hầm")]
        [Tooltip("Người chơi thấp hơn độ cao này được coi là đang ở Tầng hầm")]
        [SerializeField] private float basementMaxY = -4f;
        [Tooltip("Phải đứng trên sàn Tầng hầm bấy nhiêu giây (ra khỏi thang máy) mới lưu CP7")]
        [SerializeField] private float basementSettleTime = 1.5f;

        private ServerPuzzleController serverPuzzle;
        private SubjectZeroAI bossAI;
        private FirstPersonController player;
        private bool cp7Triggered;
        private float basementEnterTime = -1f;

        private void OnEnable()
        {
            GameEvents.OnFloor2Completed += HandleFloor2Completed;
            SubjectZeroAI.OnBossDefeated += HandleBossDefeated;
        }

        private void OnDisable()
        {
            GameEvents.OnFloor2Completed -= HandleFloor2Completed;
            SubjectZeroAI.OnBossDefeated -= HandleBossDefeated;
        }

        private void HandleFloor2Completed()
        {
            if (boss != null && !boss.activeSelf && !DoorController.IsSubjectZeroDefeated)
            {
                boss.SetActive(true);
            }
        }

        private void HandleBossDefeated()
        {
            DoorController.SetSubjectZeroDefeated(true);
            QuestManager.Instance.CompleteQuest(QuestBossFight, "HOÀN THÀNH: Đã hạ Subject Zero", 2.5f);
            StartCoroutine(AfterBossDefeatedRoutine());
        }

        private IEnumerator AfterBossDefeatedRoutine()
        {
            yield return new WaitForSeconds(4.5f);

            // Người chơi chết trong 4.5s này và quay lại Checkpoint lúc chưa hạ Trùm (Trùm sống lại) -> không lưu CP8
            if (!DoorController.IsSubjectZeroDefeated) yield break;

            QuestManager.Instance.ActivateOrUpdateQuest(
                QuestEscape,
                "THOÁT KHỎI PHÒNG THÍ NGHIỆM\n- Tới Cửa Thoát Hiểm chính ở Tầng hầm\n- Quẹt Thẻ Từ Cao Cấp (Đã Kích Hoạt) để mở cửa");

            CachePlayer();
            PlayerHealth health = player != null ? player.GetComponent<PlayerHealth>() : null;
            if (health != null && !health.IsDead)
            {
                health.SaveCheckpoint(player.transform.position, player.transform.rotation, Cp8Label, notify: true);
            }
        }

        private void LateUpdate()
        {
            if (boss == null) return;

            if (serverPuzzle == null)
            {
                serverPuzzle = FindFirstObjectByType<ServerPuzzleController>(FindObjectsInactive.Include);
                if (serverPuzzle == null) return;
            }
            if (bossAI == null) bossAI = boss.GetComponent<SubjectZeroAI>();

            // Đồng bộ sau khi tải Save / quay lại Checkpoint:
            // - Chưa kích hoạt Thẻ Từ Cao Cấp -> Trùm ẩn.
            // - Đã hạ Trùm (tải lại từ CP8 / khe lưu) -> Trùm không xuất hiện lại; xác Trùm vừa hạ thì giữ nguyên.
            bool bossCorpse = bossAI != null && bossAI.IsDead;
            bool shouldBeActive = serverPuzzle.IsCardActivated && !DoorController.IsSubjectZeroDefeated;
            if (!bossCorpse && boss.activeSelf != shouldBeActive)
            {
                boss.SetActive(shouldBeActive);
            }

            UpdateBasementIntro();
        }

        private void UpdateBasementIntro()
        {
            if (cp7Triggered || !boss.activeSelf || DoorController.IsSubjectZeroDefeated) return;
            if (GameFlowManager.CurrentState != GameFlowState.Playing) return;

            CachePlayer();
            if (player == null) return;
            PlayerHealth health = player.GetComponent<PlayerHealth>();
            if (health == null || health.IsDead) return;

            // Đã lưu CP7 trước đó (vừa tải lại khe lưu tại CP7) -> không phát lại cảnh mở đầu
            if (CheckpointSnapshotManager.HasInstance &&
                CheckpointSnapshotManager.Instance.CurrentCheckpointLabel == Cp7Label)
            {
                cp7Triggered = true;
                return;
            }

            CharacterController cc = player.GetComponent<CharacterController>();
            bool inBasement = player.transform.position.y < basementMaxY && cc != null && cc.enabled && cc.isGrounded;
            if (!inBasement)
            {
                basementEnterTime = -1f;
                return;
            }

            if (basementEnterTime < 0f) basementEnterTime = Time.time;
            if (Time.time - basementEnterTime < basementSettleTime) return;

            cp7Triggered = true;
            // Đặt nhiệm vụ trước khi lưu để quay lại CP7 vẫn giữ đúng mục tiêu
            QuestManager.Instance.ActivateOrUpdateQuest(
                QuestBossFight,
                "ĐỐI ĐẦU SUBJECT ZERO\n- Dụ nó vào bẫy: Cầu dao Phòng máy phát / Bồn khí gas đỏ\n- Bắn vào lõi đỏ trên lưng khi nó bị choáng");
            health.SaveCheckpoint(player.transform.position, player.transform.rotation, Cp7Label, notify: false);
            StartCoroutine(Sb9IntroRoutine());
        }

        private IEnumerator Sb9IntroRoutine()
        {
            if (player != null) player.TriggerCameraShake(1.2f, 0.08f);
            GameHUDManager.Instance.ShowNotification("Một tiếng gầm rung chuyển cả Tầng hầm... SUBJECT ZERO đã thoát khỏi bồn chứa! (Đã lưu Checkpoint CP7)", 4.5f);

            yield return new WaitForSeconds(5f);
            GameHUDManager.Instance.ShowNotification("Đạn thường gần như vô dụng với lớp giáp của nó. Hãy dùng môi trường để làm nó choáng!", 4f);
        }

        private void CachePlayer()
        {
            if (player == null) player = FindFirstObjectByType<FirstPersonController>();
        }
    }
}
