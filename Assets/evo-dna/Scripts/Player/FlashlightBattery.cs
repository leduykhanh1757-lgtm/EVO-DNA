using UnityEngine;
using EvoDNA.Systems;
using EvoDNA.UI;

namespace EvoDNA.Player
{
    [DisallowMultipleComponent]
    public class FlashlightBattery : MonoBehaviour
    {
        [Header("Battery Settings")]
        [SerializeField] private float batteryCapacity = 180f;
        [SerializeField] private float normalDrainRate = 1f;
        [SerializeField] private float uvDrainRate = 2f;

        [Header("Runtime State")]
        [SerializeField] private float currentEnergy = 0f;

        private InventoryManager inventory;
        private FlashlightController flashlight;

        private bool hasInstalledFirstBattery = false;
        private bool hasShownLowBatteryWarning = false;

        public float CurrentEnergy => currentEnergy;
        public bool HasInstalledFirstBattery => hasInstalledFirstBattery;

        public void RestoreFromCheckpoint(float savedEnergy, bool savedInstalledFirst)
        {
            currentEnergy = Mathf.Clamp(savedEnergy, 0f, batteryCapacity);
            hasInstalledFirstBattery = savedInstalledFirst;
            hasShownLowBatteryWarning = false;
        }

        public float BatteryPercentage =>
            Mathf.Clamp01(currentEnergy / batteryCapacity);

        public bool HasEnergy => currentEnergy > 0f;

        public int ReserveBatteryCount =>
            inventory != null ? inventory.GetBatteryCount() : 0;

        private void Awake()
        {
            inventory = GetComponent<InventoryManager>();
            flashlight = GetComponent<FlashlightController>();
        }

        public bool TryInstallBattery()
        {
            if (HasEnergy)
                return true;

            if (inventory == null)
                inventory = GetComponent<InventoryManager>();

            if (inventory == null)
                return false;

            if (!inventory.HasCategory(ItemCategory.Flashlight))
                return false;

            if (!inventory.TryConsumeBattery())
                return false;

            currentEnergy = batteryCapacity;
            hasShownLowBatteryWarning = false;

            if (!hasInstalledFirstBattery)
            {
                hasInstalledFirstBattery = true;

                if (GameHUDManager.HasInstance)
                {
                    bool hasUV = flashlight != null && flashlight.HasUVUpgrade;

                    GameHUDManager.Instance.ShowNotification(hasUV ? "Đã lắp pin! [Q] Bật/Tắt đèn | [V] Chuyển UV" : "Đã lắp pin! [Q] Bật/Tắt đèn pin", 5.0f);
                }
            }
            else
            {
                if (GameHUDManager.HasInstance)
                {
                    GameHUDManager.Instance.ShowNotification("Đã tự động thay pin mới! Pin dự trữ: " + ReserveBatteryCount, 2.5f);
                }
            }

            return true;
        }

        public bool DrainBattery(bool isUVMode, float deltaTime)
        {
            if (!HasEnergy && !TryInstallBattery())
                return false;

            float drainRate = isUVMode ? uvDrainRate : normalDrainRate;

            currentEnergy = Mathf.Max(0f, currentEnergy - drainRate * deltaTime);

            if (!HasEnergy)
                return TryInstallBattery();

            // Cảnh báo khi pin còn 25% hoặc thấp hơn
            if (BatteryPercentage <= 0.25f && !hasShownLowBatteryWarning)
            {
                hasShownLowBatteryWarning = true;

                if (GameHUDManager.HasInstance)
                {
                    GameHUDManager.Instance.ShowNotification("Pin yếu! Pin dự trữ còn: " + ReserveBatteryCount, 3.0f);
                }
            }

            return true;
        }
    }
}