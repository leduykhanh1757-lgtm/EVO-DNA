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
        [Tooltip("Quái đệ đánh cùng Trùm: ẩn từ đầu game, xuất hiện cùng lúc với Trùm")]
        [SerializeField] private MonsterAI[] minions;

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

        private const float AlarmDelay = 5f; // khoảng lặng sau khi thanh tiến trình xong
        private const float AlarmNoticeDuration = 5.3f; // bằng thời lượng báo động đỏ
        private const float MinionCallInterval = 3f;
        private const int DistantStepCount = 6;
        private const float TravelTensionVolume = 0.16f;
        private const float BasementTensionVolume = 0.26f;
        private AudioSource footstepSource;
        private Coroutine pendingAlarm;
        private float nextMinionCallTime;

        private void OnEnable()
        {
            GameEvents.OnFloor2Completed += HandleFloor2Completed;
            SubjectZeroAI.OnBossDefeated += HandleBossDefeated;
            GameEvents.OnPlayerRespawned += CancelPendingAlarm;
        }

        private void OnDisable()
        {
            GameEvents.OnFloor2Completed -= HandleFloor2Completed;
            SubjectZeroAI.OnBossDefeated -= HandleBossDefeated;
            GameEvents.OnPlayerRespawned -= CancelPendingAlarm;
            CancelPendingAlarm();
            if (AudioManager.HasInstance) AudioManager.Instance.SetBossTension(0f);
        }

        private void HandleFloor2Completed()
        {
            if (boss != null && !boss.activeSelf && !DoorController.IsSubjectZeroDefeated)
            {
                boss.SetActive(true);
                // Thanh tiến trình kích hoạt thẻ vừa chạy xong: lặng 5 giây rồi báo động đỏ + nhạc mới nổi lên
                CancelPendingAlarm();
                pendingAlarm = StartCoroutine(DelayedAlarmRoutine());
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

        private IEnumerator DelayedAlarmRoutine()
        {
            yield return new WaitForSeconds(AlarmDelay);
            pendingAlarm = null;
            if (bossAI != null && bossAI.HasEncounteredPlayer) yield break;
            BossAwakeningAlarm.Play();
            // Thông báo Trùm xuất hiện hiện suốt đoạn báo động đỏ
            GameHUDManager.Instance.ShowNotification("CẢNH BÁO! Bồn chứa dưới Tầng hầm đã vỡ... SUBJECT ZERO ĐÃ THỨC TỈNH VÀ THOÁT RA NGOÀI!", AlarmNoticeDuration);
        }

        // Chết / quay lại Checkpoint trong lúc đang chờ -> không phát báo động muộn
        private void CancelPendingAlarm()
        {
            if (pendingAlarm == null) return;
            StopCoroutine(pendingAlarm);
            pendingAlarm = null;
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

            UpdateMinions();
            UpdateTensionMusic(shouldBeActive && pendingAlarm == null);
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

            // Đã lưu CP7 trước đó (vừa tải lại khe lưu tại CP7), hoặc nhiệm vụ đối đầu đã kích hoạt từ trước
            // (vd. tải lại checkpoint thang máy Tầng hầm sau CP7) -> không phát lại SB9 và không lưu đè CP7
            if ((CheckpointSnapshotManager.HasInstance &&
                 CheckpointSnapshotManager.Instance.CurrentCheckpointLabel == Cp7Label) ||
                QuestManager.Instance.GetQuestState(QuestBossFight) != QuestState.Locked)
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
            // Chưa gầm, chưa rung mạnh (để dành cho lúc chạm mặt): chỉ có tiếng bước chân nặng nề từ xa vọng lại
            StartCoroutine(DistantFootstepsRoutine());
            GameHUDManager.Instance.ShowNotification("Tiếng bước chân nặng nề vang vọng đâu đó... SUBJECT ZERO đang lảng vảng quanh đây! (Đã lưu Checkpoint CP7)", 4.5f);

            yield return new WaitForSeconds(5f);
            GameHUDManager.Instance.ShowNotification("Đạn thường gần như vô dụng với lớp giáp của nó. Hãy dùng môi trường để làm nó choáng!", 4f);
        }

        // Đệ của Trùm: ẩn / hiện theo Thẻ Từ Cao Cấp như Trùm (hạ Trùm rồi thì đệ vẫn còn, phải tự xử lý).
        // Khi Trùm đang giao chiến, cứ vài giây gọi đệ chạy tới chỗ người chơi.
        private void UpdateMinions()
        {
            if (minions == null || minions.Length == 0) return;

            bool shouldBeActive = serverPuzzle.IsCardActivated;
            bool bossFighting = bossAI != null && boss.activeSelf && !bossAI.IsDead &&
                                bossAI.HasEncounteredPlayer && bossAI.State != SubjectZeroAI.BossState.Dormant;
            bool callNow = bossFighting && Time.time >= nextMinionCallTime;
            if (callNow)
            {
                nextMinionCallTime = Time.time + MinionCallInterval;
                CachePlayer();
            }

            for (int i = 0; i < minions.Length; i++)
            {
                MonsterAI minion = minions[i];
                if (minion == null) continue;
                minion.SetAbilityRewardOverride(MonsterAbilityType.ArmorPiercingAmmo);
                if (minion.gameObject.activeSelf != shouldBeActive) minion.gameObject.SetActive(shouldBeActive);
                if (callNow && player != null) minion.AlertToPosition(player.transform.position);
            }
        }

        // Bước chân nặng: tiến lại gần dần (to dần), mỗi bước rung rất nhẹ. Dừng ngay khi Trùm gặp người chơi.
        private IEnumerator DistantFootstepsRoutine()
        {
            AudioLibrary lib = AudioManager.HasInstance ? AudioManager.Instance.Library : null;
            if (lib == null || lib.jumpLand == null) yield break;

            if (footstepSource == null)
            {
                footstepSource = gameObject.AddComponent<AudioSource>();
                footstepSource.playOnAwake = false;
                footstepSource.spatialBlend = 0f;
            }

            for (int i = 0; i < DistantStepCount; i++)
            {
                if (GameFlowManager.CurrentState != GameFlowState.Playing) yield break;
                if (bossAI != null && (bossAI.HasEncounteredPlayer || bossAI.IsDead)) yield break;

                float k = i / (float)(DistantStepCount - 1);
                footstepSource.pitch = Random.Range(0.48f, 0.54f);
                footstepSource.PlayOneShot(lib.jumpLand, Mathf.Lerp(0.45f, 0.95f, k) * GameFlowManager.CurrentSfxVolume);
                if (player != null) player.TriggerCameraShake(0.3f, Mathf.Lerp(0.05f, 0.11f, k));
                yield return new WaitForSeconds(1.05f);
            }
        }

        // Nhạc căng thẳng nhỏ nối từ lúc báo động đỏ tan đi tới khi gặp Trùm; to hơn một chút khi đã xuống Tầng hầm
        private void UpdateTensionMusic(bool bossAwake)
        {
            if (!AudioManager.HasInstance) return;

            float volume = 0f;
            if (bossAwake && bossAI != null && !bossAI.IsDead && !bossAI.HasEncounteredPlayer)
            {
                CachePlayer();
                bool inBasement = player != null && player.transform.position.y < basementMaxY;
                volume = inBasement ? BasementTensionVolume : TravelTensionVolume;
            }
            AudioManager.Instance.SetBossTension(volume);
        }

        private void CachePlayer()
        {
            if (player == null) player = FindFirstObjectByType<FirstPersonController>();
        }
    }
}
