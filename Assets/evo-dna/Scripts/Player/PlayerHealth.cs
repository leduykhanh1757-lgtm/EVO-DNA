using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using EvoDNA.AI;
using EvoDNA.Audio;
using EvoDNA.Interaction;
using EvoDNA.Systems;
using EvoDNA.UI;

namespace EvoDNA.Player
{
    public class PlayerHealth : MonoBehaviour
    {
        public const int MaxMedkitStack = 3;
        public const int MaxBandageStack = 3;

        [Header("Health & Healing (GDD Table 9.1 & 9.2)")]
        [SerializeField] private float maxHealth = 100f;
        [SerializeField] private float currentHealth = 100f;
        [SerializeField] private int medkitCount = 1;
        [SerializeField] private int bandageCount = 1;
        [SerializeField] private float medkitHealAmount = 50f;
        [SerializeField] private float medkitUseDuration = 3.0f;
        [SerializeField] private float bandageHealAmount = 25f;
        [SerializeField] private float bandageUseDuration = 1.5f;
        [SerializeField] private float combatCooldownBeforeHeal = 5.0f;
        [SerializeField] private float damageInvulnerabilitySeconds = 0.8f;

        [Header("UI Blood Overlay")]
        [SerializeField] private Texture2D bloodOverlayTexture;
        [SerializeField] private float bloodMaxAlpha = 0.88f;
        [SerializeField] private float bloodFadeSpeed = 0.65f;

        [Header("Checkpoint")]
        [SerializeField] private Vector3 checkpointPosition;
        [SerializeField] private Quaternion checkpointRotation = Quaternion.identity;

        private FirstPersonController fpController;
        private InventoryManager inventoryManager;
        private float lastAttackedTime = -999f;
        private float invulnerableUntil = -999f;
        private float currentBloodAlpha;
        private bool isDead;

        // Timed healing state (GDD: bị đánh trúng sẽ hủy hồi máu và không mất vật phẩm)
        private bool isHealing;
        private bool healingUsesMedkit;
        private float healElapsed;
        private float healTotalDuration;

        public float CurrentHealth => currentHealth;
        public float MaxHealth => maxHealth;
        public bool IsLowHealth => currentHealth > 0f && currentHealth <= 30f;
        public bool IsDead => isDead;
        public bool IsHealing => isHealing;
        public int MedkitCount => medkitCount;
        public int BandageCount => bandageCount;
        public bool IsUnderAttack => (Time.time - lastAttackedTime) < combatCooldownBeforeHeal ||
                                     MonsterAI.IsAnyMonsterAttackingNear(transform.position, 3.0f);

        private void Awake()
        {
            fpController = GetComponent<FirstPersonController>();
            inventoryManager = GetComponent<InventoryManager>();
        }

        private void Start()
        {
            checkpointPosition = transform.position;
            checkpointRotation = transform.rotation;
            GameEvents.RaisePlayerHealthChanged(currentHealth, maxHealth);
            StartCoroutine(CaptureInitialCheckpointAfterSceneReady());
        }

        private IEnumerator CaptureInitialCheckpointAfterSceneReady()
        {
            // Chờ 1 frame để toàn bộ Quái (NavMesh Warp) và Cửa hoàn tất khởi tạo rồi mới chụp CP0
            yield return null;
            if (!CheckpointSnapshotManager.Instance.HasSnapshot)
            {
                SaveCheckpoint(transform.position, transform.rotation, "CP0 - Phòng Khởi Đầu", notify: false);
            }
        }

        private void Update()
        {
            if (GameFlowManager.IsGameplayBlocked)
            {
                return;
            }

            // Viền máu mờ dần (khi HP <= 30 giữ viền đỏ nhẹ nhấp nháy cảnh báo)
            float minBlood = IsLowHealth ? (0.28f + Mathf.Sin(Time.time * 4.5f) * 0.08f) : 0f;
            if (currentBloodAlpha > minBlood)
            {
                currentBloodAlpha = Mathf.MoveTowards(currentBloodAlpha, minBlood, Time.deltaTime * bloodFadeSpeed);
            }
            else if (IsLowHealth)
            {
                currentBloodAlpha = minBlood;
            }
            GameHUDManager.Instance.SetBloodOverlay(bloodOverlayTexture, currentBloodAlpha);

            if (isDead) return;

            if (isHealing)
            {
                UpdateHealingProgress();
                return;
            }

            Keyboard kb = Keyboard.current;
            if (kb == null || DoorController.IsPasscodePopupOpen || GameHUDManager.IsAnyOverlayPopupOpen)
            {
                return;
            }

            // Phím H: Hồi máu thông minh (ưu tiên Băng gạc nếu mất <= 25 HP, ngược lại Bộ sơ cứu)
            if (kb.hKey.wasPressedThisFrame)
            {
                TryStartSmartHeal();
            }
        }

        private void UpdateHealingProgress()
        {
            healElapsed += Time.deltaTime;
            float progress = Mathf.Clamp01(healElapsed / Mathf.Max(0.1f, healTotalDuration));
            string itemLabel = healingUsesMedkit ? "Đang dùng Bộ Sơ Cứu (+50 HP)..." : "Đang quấn Băng Gạc (+25 HP)...";
            GameHUDManager.Instance.SetActionProgress(true, itemLabel, progress);

            if (healElapsed >= healTotalDuration)
            {
                FinishHeal();
            }
        }

        private void FinishHeal()
        {
            isHealing = false;
            if (fpController != null) fpController.SetHealingLock(false);
            GameHUDManager.Instance.SetActionProgress(false, string.Empty, 0f);

            float amount = healingUsesMedkit ? medkitHealAmount : bandageHealAmount;
            if (healingUsesMedkit)
            {
                medkitCount = Mathf.Max(0, medkitCount - 1);
                if (inventoryManager != null) inventoryManager.ConsumeFirstOfCategory(ItemCategory.Medkit);
            }
            else
            {
                bandageCount = Mathf.Max(0, bandageCount - 1);
                if (inventoryManager != null) inventoryManager.ConsumeFirstOfCategory(ItemCategory.Bandage);
            }

            currentHealth = Mathf.Min(maxHealth, currentHealth + amount);
            if (!IsLowHealth)
            {
                currentBloodAlpha = 0f;
                GameHUDManager.Instance.SetBloodOverlay(bloodOverlayTexture, 0f);
            }

            string nameUsed = healingUsesMedkit ? "Bộ Sơ Cứu" : "Băng Gạc";
            GameHUDManager.Instance.ShowNotification($"Đã dùng {nameUsed} (+{Mathf.RoundToInt(amount)} HP | HP: {Mathf.RoundToInt(currentHealth)}/{Mathf.RoundToInt(maxHealth)})", 2.2f);
            GameEvents.RaisePlayerHealthChanged(currentHealth, maxHealth);
        }

        public void CancelHealing(string reasonMessage = "")
        {
            if (!isHealing) return;

            isHealing = false;
            if (fpController != null) fpController.SetHealingLock(false);
            GameHUDManager.Instance.SetActionProgress(false, string.Empty, 0f);

            if (!string.IsNullOrEmpty(reasonMessage))
            {
                GameHUDManager.Instance.ShowNotification(reasonMessage, 2.2f);
            }
        }

        public void TakeDamage(float damage, bool ignoreInvulnerability = false)
        {
            if (isDead || currentHealth <= 0f || damage <= 0f)
            {
                return;
            }

            // Bất tử trong cú lao 0.3s của năng lực Dash
            if (!ignoreInvulnerability && fpController != null && fpController.IsDashInvulnerable)
            {
                return;
            }

            // GDD 9.1: 0.8 giây miễn nhiễm sát thương liên tiếp
            if (!ignoreInvulnerability && Time.time < invulnerableUntil)
            {
                return;
            }

            invulnerableUntil = Time.time + damageInvulnerabilitySeconds;
            lastAttackedTime = Time.time;

            if (isHealing)
            {
                CancelHealing("Bị tấn công! Hủy hồi máu (không mất vật phẩm).");
            }

            currentHealth = Mathf.Max(0f, currentHealth - damage);
            currentBloodAlpha = bloodMaxAlpha;
            GameHUDManager.Instance.SetBloodOverlay(bloodOverlayTexture, currentBloodAlpha);

            GameEvents.RaisePlayerDamaged(damage);
            GameEvents.RaisePlayerHealthChanged(currentHealth, maxHealth);

            if (currentHealth <= 0f)
            {
                HandleDeath();
            }
        }

        public bool TryStartSmartHeal()
        {
            float missing = maxHealth - currentHealth;
            if (missing <= 0.1f)
            {
                GameHUDManager.Instance.ShowNotification("Máu đang đầy!", 1.5f);
                return false;
            }

            // GDD Bảng 9.2: Mất <= 25 HP ưu tiên dùng Băng gạc, ngược lại ưu tiên Bộ sơ cứu
            if (missing <= bandageHealAmount)
            {
                if (bandageCount > 0) return TryHealSpecific(useMedkit: false);
                if (medkitCount > 0) return TryHealSpecific(useMedkit: true);
            }
            else
            {
                if (medkitCount > 0) return TryHealSpecific(useMedkit: true);
                if (bandageCount > 0) return TryHealSpecific(useMedkit: false);
            }

            GameHUDManager.Instance.ShowNotification("Không có Băng gạc hay Bộ sơ cứu trong hành trang!", 2.0f);
            return false;
        }

        public bool TryHeal()
        {
            return TryStartSmartHeal();
        }

        public bool TryHealSpecific(bool useMedkit)
        {
            if (isDead || isHealing) return false;
            if (currentHealth >= maxHealth)
            {
                GameHUDManager.Instance.ShowNotification("Máu đang đầy!", 1.5f);
                return false;
            }
            if (fpController != null && fpController.IsHidden)
            {
                GameHUDManager.Instance.ShowNotification("Không thể hồi máu khi đang ẩn nấp!", 1.8f);
                return false;
            }
            if (IsUnderAttack)
            {
                GameHUDManager.Instance.ShowNotification("Đang bị quái tấn công! Hãy cắt đuôi (chờ 5 giây an toàn) để hồi máu.", 2.2f);
                return false;
            }

            if (useMedkit && medkitCount <= 0) return false;
            if (!useMedkit && bandageCount <= 0) return false;

            isHealing = true;
            healingUsesMedkit = useMedkit;
            healElapsed = 0f;
            healTotalDuration = useMedkit ? medkitUseDuration : bandageUseDuration;
            if (fpController != null) fpController.SetHealingLock(true);
            AudioManager.Instance.PlayMedkitUse();
            return true;
        }

        public void SetBloodTexture(Texture2D tex)
        {
            bloodOverlayTexture = tex;
        }

        public bool CanAddMedkit(int count = 1) => medkitCount + count <= MaxMedkitStack;
        public bool CanAddBandage(int count = 1) => bandageCount + count <= MaxBandageStack;

        public void AddMedkit(int count = 1)
        {
            medkitCount = Mathf.Clamp(medkitCount + count, 0, MaxMedkitStack);
        }

        public void AddBandage(int count = 1)
        {
            bandageCount = Mathf.Clamp(bandageCount + count, 0, MaxBandageStack);
        }

        public void SetMedicalCountsForCheckpoint(int savedMedkits, int savedBandages)
        {
            medkitCount = Mathf.Clamp(savedMedkits, 0, MaxMedkitStack);
            bandageCount = Mathf.Clamp(savedBandages, 0, MaxBandageStack);
        }

        public void RestoreHealthValueForLoad(float savedHp)
        {
            isDead = false;
            CancelHealing();
            lastAttackedTime = -999f;
            invulnerableUntil = Time.time + 1.0f;
            currentHealth = Mathf.Clamp(savedHp <= 0f ? maxHealth : savedHp, 1f, maxHealth);
            currentBloodAlpha = IsLowHealth ? 0.28f : 0f;
            if (GameHUDManager.HasInstance)
            {
                GameHUDManager.Instance.SetBloodOverlay(bloodOverlayTexture, currentBloodAlpha);
            }
            GameEvents.RaisePlayerHealthChanged(currentHealth, maxHealth);
        }

        public void SaveCheckpoint(Vector3 pos, Quaternion rot, string checkpointLabel = "Checkpoint", bool notify = false)
        {
            checkpointPosition = pos;
            checkpointRotation = rot;
            CheckpointSnapshotManager.Instance.CaptureCheckpoint(checkpointLabel, pos, rot, notify);
        }

        private void HandleDeath()
        {
            isDead = true;
            CancelHealing();

            if (HidingSpot.ActivePlayerHidingSpot != null)
            {
                HidingSpot.ActivePlayerHidingSpot.ExitHiding();
            }

            GameEvents.RaisePlayerDied();
        }

        public void RespawnAtCheckpoint()
        {
            isDead = false;
            CancelHealing();
            lastAttackedTime = -999f;
            invulnerableUntil = Time.time + 1.5f;

            currentHealth = maxHealth;
            currentBloodAlpha = 0f;
            GameHUDManager.Instance.SetBloodOverlay(bloodOverlayTexture, 0f);

            bool restoredWorld = CheckpointSnapshotManager.Instance.RestoreLastCheckpoint(this);
            if (!restoredWorld)
            {
                CharacterController cc = GetComponent<CharacterController>();
                if (cc != null) cc.enabled = false;
                transform.SetPositionAndRotation(checkpointPosition, checkpointRotation);
                if (cc != null) cc.enabled = true;

                if (fpController != null)
                {
                    fpController.ResetForCheckpoint();
                }

                if (inventoryManager != null)
                {
                    inventoryManager.RestoreInventoryOnDeath();
                }
            }

            GameEvents.RaisePlayerHealthChanged(currentHealth, maxHealth);
            GameEvents.RaisePlayerRespawned();
        }
    }
}
