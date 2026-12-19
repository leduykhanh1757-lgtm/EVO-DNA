using System;
using UnityEngine;
using UnityEngine.InputSystem;
using EvoDNA.AI;
using EvoDNA.Audio;
using EvoDNA.Interaction;
using EvoDNA.Systems;
using EvoDNA.UI;

namespace EvoDNA.Player
{
    [RequireComponent(typeof(FirstPersonController))]
    public class DNAAbilitySystem : MonoBehaviour
    {
        [Header("Current Copied DNA Ability (GDD: Only 1 Slot, Key X)")]
        [SerializeField] private MonsterAbilityType currentAbility = MonsterAbilityType.None;

        [Header("Crawler Ability: Dash (GDD Table 6.4)")]
        [SerializeField] private float dashBurstDistance = 4.0f;
        [SerializeField] private float dashBurstDuration = 0.3f;
        [SerializeField] private float dashPostSpeedMultiplier = 1.5f;
        [SerializeField] private float dashPostBoostDuration = 3.0f;
        [SerializeField] private float dashCooldown = 15.0f;
        [SerializeField] private float dashNoiseRadius = 8.0f;

        private const float MinimumCloakDuration = 10.0f;
        private const float MinimumCloakPostCooldown = 10.0f;

        [Header("Infiltrator Ability: Invisibility (GDD Table 6.4)")]
        [SerializeField] private float cloakDuration = 10.0f;
        [SerializeField] private float cloakCooldown = 20.0f;

        [Header("Boss Minion Ability: Armor-Piercing Ammo")]
        [SerializeField] private float armorPiercingDuration = 12.0f;
        [SerializeField] private float armorPiercingCooldown = 22.0f;

        private FirstPersonController fpController;
        private PlayerHealth playerHealth;
        private float nextReadyTime;
        private float activeTotalCooldown = 15f;
        private bool isCloaked;
        private float cloakEndTime;
        private bool isArmorPiercingActive;
        private float armorPiercingEndTime;
        private bool hasTriggeredFirstParasiteSB5;

        public MonsterAbilityType CurrentAbility => currentAbility;
        public bool IsCloaked => isCloaked;
        public float CloakRemaining => isCloaked ? Mathf.Max(0f, cloakEndTime - Time.time) : 0f;
        public bool IsArmorPiercingActive => isArmorPiercingActive && Time.time < armorPiercingEndTime;
        public float ArmorPiercingRemaining => IsArmorPiercingActive ? Mathf.Max(0f, armorPiercingEndTime - Time.time) : 0f;
        public bool HasTriggeredFirstParasiteSB5 => hasTriggeredFirstParasiteSB5;
        public float CooldownRemaining => Mathf.Max(0f, nextReadyTime - Time.time);

        public void RestoreFromCheckpoint(MonsterAbilityType savedAbility, bool savedParasiteSB5)
        {
            EndCloak(notify: false);
            isArmorPiercingActive = false;
            armorPiercingEndTime = 0f;
            currentAbility = savedAbility;
            hasTriggeredFirstParasiteSB5 = savedParasiteSB5;
            nextReadyTime = 0f;
            activeTotalCooldown = GetAbilityCooldown(savedAbility);
            GameEvents.RaiseAbilityCopied(currentAbility);
            PushAbilityHUD();
        }

        private float GetAbilityCooldown(MonsterAbilityType ability)
        {
            switch (ability)
            {
                case MonsterAbilityType.InfiltratorCloak: return cloakCooldown;
                case MonsterAbilityType.ArmorPiercingAmmo: return armorPiercingCooldown;
                default: return dashCooldown;
            }
        }

        public static string GetAbilityDisplayName(MonsterAbilityType ability)
        {
            switch (ability)
            {
                case MonsterAbilityType.CrawlerDash: return "Lướt Nhanh (Dash)";
                case MonsterAbilityType.InfiltratorCloak: return "Tàng Hình (Invisibility)";
                case MonsterAbilityType.ArmorPiercingAmmo: return "Đạn Xuyên Giáp";
                default: return "Chưa có năng lực";
            }
        }

        private void Awake()
        {
            fpController = GetComponent<FirstPersonController>();
            playerHealth = GetComponent<PlayerHealth>();
            // Đảm bảo giá trị tàng hình đạt tối thiểu 10 giây và hồi chiêu đủ lớn để luôn có tối thiểu 10s hồi chiêu sau khi hết tàng hình
            // (tránh Scene cũ serialize cloakDuration=4, cloakCooldown=8 làm hết 10s tàng hình là dùng được luôn)
            if (cloakDuration < MinimumCloakDuration)
            {
                cloakDuration = MinimumCloakDuration;
            }
            if (cloakCooldown < cloakDuration + MinimumCloakPostCooldown)
            {
                cloakCooldown = cloakDuration + MinimumCloakPostCooldown;
            }
        }

        private void Start()
        {
            PushAbilityHUD();
        }

        private void Update()
        {
            if (GameFlowManager.IsGameplayBlocked) return;

            if (isCloaked && Time.time >= cloakEndTime)
            {
                EndCloak(notify: true);
            }

            if (isArmorPiercingActive && Time.time >= armorPiercingEndTime)
            {
                isArmorPiercingActive = false;
                if (GameHUDManager.HasInstance)
                {
                    GameHUDManager.Instance.ShowNotification("Đã hết hiệu ứng Đạn Xuyên Giáp.", 1.5f);
                }
            }

            PushAbilityHUD();

            Keyboard kb = Keyboard.current;
            if (kb == null || DoorController.IsPasscodePopupOpen || GameHUDManager.IsAnyOverlayPopupOpen)
            {
                return;
            }

            // GDD Bảng 3.1 & 6.4: Phím X kích hoạt năng lực sao chép
            if (kb.xKey.wasPressedThisFrame)
            {
                TryUseAbility();
            }
        }

        /// <summary>
        /// GDD SB5: Lần đầu hạ Kẻ Bò Trườn khi khe năng lực còn trống -> kích hoạt sự kiện ký sinh + CP3.
        /// </summary>
        public bool TryTriggerFirstParasiteEvent()
        {
            if (hasTriggeredFirstParasiteSB5 || currentAbility != MonsterAbilityType.None)
            {
                return false;
            }

            hasTriggeredFirstParasiteSB5 = true;
            CopyAbility(MonsterAbilityType.CrawlerDash);

            if (playerHealth != null)
            {
                playerHealth.SaveCheckpoint(transform.position, transform.rotation, "CP3 - Ký Sinh DNA Lần Đầu (SB5)", notify: false);
            }

            GameHUDManager.Instance.TriggerBriefBlackFade(1.2f);
            AudioManager.Instance.PlayUiSaveGame();
            GameHUDManager.Instance.ShowNotification(
                "Một sinh vật ký sinh từ xác Kẻ Bò Trườn đã nhập vào cơ thể! Mở khóa LƯỚT NHANH — Bấm [X] để dùng (Checkpoint CP3 đã lưu).",
                5.0f);
            return true;
        }

        /// <summary>
        /// GDD Hình 6.1: Xử lý hoàn tất giữ Chuột Trái 2s trên xác quái vật.
        /// </summary>
        public void RequestAbsorbFromMonster(MonsterAI deadMonster)
        {
            if (deadMonster == null || !deadMonster.CanBeAbsorbed) return;

            MonsterAbilityType reward = deadMonster.AbilityReward;

            // Hấp thụ cùng loại năng lực đang giữ -> chỉ làm mới thời gian hồi chiêu
            if (currentAbility == reward)
            {
                nextReadyTime = 0f;
                deadMonster.MarkDnaAbsorbed();
                PushAbilityHUD();
                GameHUDManager.Instance.ShowNotification(
                    $"Đã hấp thụ DNA cùng loại — Làm mới hồi chiêu {GetAbilityDisplayName(reward)}!",
                    2.6f);
                return;
            }

            // Khe đang trống -> nhận luôn năng lực mới
            if (currentAbility == MonsterAbilityType.None)
            {
                deadMonster.MarkDnaAbsorbed();
                CopyAbility(reward);
                GameHUDManager.Instance.ShowNotification(
                    $"Hấp thụ DNA thành công! Nhận năng lực: {GetAbilityDisplayName(reward)} — Bấm [X] để sử dụng.",
                    3.5f);
                return;
            }

            // Đang giữ năng lực khác -> Hỏi xác nhận ghi đè theo GDD Hình 6.1
            string oldName = GetAbilityDisplayName(currentAbility);
            string newName = GetAbilityDisplayName(reward);
            GameHUDManager.Instance.OpenConfirmDialog(
                "XÁC NHẬN GHI ĐÈ NĂNG LỰC DNA",
                $"Ghi đè [{oldName}] bằng [{newName}]?\n(Năng lực cũ sẽ mất hoàn toàn)",
                onConfirm: () =>
                {
                    if (deadMonster != null && deadMonster.CanBeAbsorbed)
                    {
                        deadMonster.MarkDnaAbsorbed();
                        CopyAbility(reward);
                        GameHUDManager.Instance.ShowNotification(
                            $"Đã ghi đè năng lực mới: {newName} — Bấm [X] để sử dụng.",
                            3.0f);
                    }
                },
                onCancel: () =>
                {
                    GameHUDManager.Instance.ShowNotification($"Giữ nguyên năng lực cũ: {oldName}.", 2.0f);
                });
        }

        public void CopyAbility(MonsterAbilityType newAbility)
        {
            CancelCloakOnAction();
            isArmorPiercingActive = false;
            armorPiercingEndTime = 0f;
            currentAbility = newAbility;
            nextReadyTime = 0f;
            activeTotalCooldown = GetAbilityCooldown(newAbility);
            GameEvents.RaiseAbilityCopied(currentAbility);
            PushAbilityHUD();
        }

        public void TryUseAbility()
        {
            if (currentAbility == MonsterAbilityType.None)
            {
                GameHUDManager.Instance.ShowNotification("Chưa sở hữu năng lực DNA nào! Hãy hạ quái và giữ [Chuột Trái 2s] trên xác để hấp thụ.", 2.6f);
                return;
            }

            if (fpController != null && (fpController.IsHidden || fpController.IsDraggingHeavyProp))
            {
                GameHUDManager.Instance.ShowNotification("Không thể kích hoạt năng lực khi đang ẩn nấp hoặc kéo đồ vật!", 2.0f);
                return;
            }

            if (playerHealth != null && (playerHealth.IsDead || playerHealth.IsHealing))
            {
                return;
            }

            if (Time.time < nextReadyTime)
            {
                GameHUDManager.Instance.ShowNotification($"Năng lực đang hồi chiêu ({Mathf.CeilToInt(CooldownRemaining)}s)!", 1.5f);
                return;
            }

            if (currentAbility == MonsterAbilityType.CrawlerDash)
            {
                activeTotalCooldown = dashCooldown;
                nextReadyTime = Time.time + dashCooldown;
                if (fpController != null)
                {
                    fpController.TriggerDashBurst(dashBurstDistance, dashBurstDuration, dashPostSpeedMultiplier, dashPostBoostDuration);
                }
                GameEvents.RaiseNoiseEmitted(transform.position, dashNoiseRadius);
                AudioManager.Instance.PlayDnaDash();
                GameHUDManager.Instance.ShowNotification("Kích hoạt LƯỚT NHANH (Dash)! Lao nhanh & tăng tốc 3 giây.", 2.0f);
            }
            else if (currentAbility == MonsterAbilityType.InfiltratorCloak)
            {
                activeTotalCooldown = cloakCooldown;
                isCloaked = true;
                cloakEndTime = Time.time + cloakDuration;
                nextReadyTime = Time.time + cloakCooldown;
                GameEvents.RaisePlayerHiddenChanged(true);
                AudioManager.Instance.PlayDnaCloak();
                GameHUDManager.Instance.ShowNotification($"Kích hoạt TÀNG HÌNH ({Mathf.RoundToInt(cloakDuration)} giây)! Lưu ý: Tấn công hoặc tương tác sẽ hủy tàng hình.", 2.4f);
            }
            else if (currentAbility == MonsterAbilityType.ArmorPiercingAmmo)
            {
                activeTotalCooldown = armorPiercingCooldown;
                isArmorPiercingActive = true;
                armorPiercingEndTime = Time.time + armorPiercingDuration;
                nextReadyTime = Time.time + armorPiercingCooldown;
                AudioManager.Instance.PlayDnaDash();
                GameHUDManager.Instance.ShowNotification($"Kích hoạt ĐẠN XUYÊN GIÁP ({Mathf.RoundToInt(armorPiercingDuration)} giây)! Bắn xuyên giáp Subject Zero gây sát thương cực lớn!", 2.8f);
            }

            PushAbilityHUD();
        }

        /// <summary>
        /// GDD Bảng 6.4: Tấn công, bắn, ném, hấp thụ hoặc tương tác sẽ hủy tàng hình ngay lập tức.
        /// </summary>
        public void CancelCloakOnAction()
        {
            if (!isCloaked) return;
            EndCloak(notify: true);
        }

        private void EndCloak(bool notify)
        {
            isCloaked = false;
            if (fpController == null || !fpController.IsHidden)
            {
                GameEvents.RaisePlayerHiddenChanged(false);
            }
            if (notify)
            {
                GameHUDManager.Instance.ShowNotification("Đã hết trạng thái Tàng hình.", 1.5f);
            }
        }

        private void PushAbilityHUD()
        {
            if (GameHUDManager.HasInstance)
            {
                bool isDashActive = currentAbility == MonsterAbilityType.CrawlerDash &&
                                    fpController != null && fpController.IsDashActive;
                bool apActive = IsArmorPiercingActive;
                float activeRem = isCloaked ? CloakRemaining : (apActive ? ArmorPiercingRemaining : 0f);
                GameHUDManager.Instance.UpdateAbilityHUD(
                    currentAbility,
                    CooldownRemaining,
                    activeTotalCooldown,
                    isCloaked,
                    isDashActive,
                    activeRem,
                    apActive);
            }
        }
    }
}
