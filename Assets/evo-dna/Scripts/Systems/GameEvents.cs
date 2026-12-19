using System;
using UnityEngine;

namespace EvoDNA.Systems
{
    public enum MonsterAbilityType
    {
        None = 0,
        CrawlerDash = 1,
        InfiltratorCloak = 2,
        ArmorPiercingAmmo = 3
    }

    public static class GameEvents
    {
        public static event Action<Vector3, float> OnNoiseEmitted;
        public static event Action<bool> OnPlayerHiddenChanged;
        public static event Action<MonsterAbilityType> OnAbilityCopied;
        public static event Action<bool, Transform, float, float> OnUVLightUpdated;
        public static event Action<float, float> OnPlayerHealthChanged;
        public static event Action<float, float> OnPlayerStaminaChanged;
        public static event Action<float> OnPlayerDamaged;
        public static event Action OnPlayerDied;
        public static event Action OnPlayerRespawned;
        public static event Action<string, string> OnDocumentCollected;
        // Sprint 4: Hoàn thành Tầng 2 (kích hoạt Thẻ Từ Cao Cấp, trước khi lưu CP6)
        public static event Action OnFloor2Completed;

        public static void RaiseNoiseEmitted(Vector3 position, float radius)
        {
            OnNoiseEmitted?.Invoke(position, radius);
        }

        public static void RaisePlayerHiddenChanged(bool isHidden)
        {
            OnPlayerHiddenChanged?.Invoke(isHidden);
        }

        public static void RaiseAbilityCopied(MonsterAbilityType ability)
        {
            OnAbilityCopied?.Invoke(ability);
        }

        public static void RaiseUVLightUpdated(bool isUVActive, Transform lightTransform, float range, float spotAngle)
        {
            OnUVLightUpdated?.Invoke(isUVActive, lightTransform, range, spotAngle);
        }

        public static void RaisePlayerHealthChanged(float currentHealth, float maxHealth)
        {
            OnPlayerHealthChanged?.Invoke(currentHealth, maxHealth);
        }

        public static void RaisePlayerStaminaChanged(float currentStamina, float maxStamina)
        {
            OnPlayerStaminaChanged?.Invoke(currentStamina, maxStamina);
        }

        public static void RaisePlayerDamaged(float damage)
        {
            OnPlayerDamaged?.Invoke(damage);
        }

        public static void RaisePlayerDied()
        {
            OnPlayerDied?.Invoke();
        }

        public static void RaisePlayerRespawned()
        {
            OnPlayerRespawned?.Invoke();
        }

        public static void RaiseDocumentCollected(string docId, string title)
        {
            OnDocumentCollected?.Invoke(docId, title);
        }

        public static void RaiseFloor2Completed()
        {
            OnFloor2Completed?.Invoke();
        }
    }
}
