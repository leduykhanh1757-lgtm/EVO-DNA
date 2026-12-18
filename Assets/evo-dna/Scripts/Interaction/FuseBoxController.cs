using UnityEngine;
using EvoDNA.Audio;
using EvoDNA.Systems;
using EvoDNA.UI;

namespace EvoDNA.Interaction
{
    /// <summary>
    /// Hộp Cầu Chì Tầng 1:
    /// - Người chơi có thể dùng Cầu Chì + Dây Điện (bấm [E]) để sửa/nối lại mạch,
    ///   HOẶC dùng Dao / Súng phá trực tiếp hộp cầu chì để mở khóa toàn bộ các cửa 'electric_door'.
    /// </summary>
    public class FuseBoxController : MonoBehaviour, IInteractable
    {
        [Header("Fuse Box Settings")]
        [SerializeField] private string boxTitle = "Hộp Cầu Chì Tầng 1";
        [Tooltip("Nếu bật: bấm [E] cần có Cầu Chì (và Dây Điện nếu bật Require Wire). Vẫn có thể phá trực tiếp bằng Dao / Súng nếu bật Allow Break With Weapon.")]
        [SerializeField] private bool requireRepairItemsForInteract = true;
        [SerializeField] private bool requireWire = false;
        [SerializeField] private bool allowBreakWithWeapon = true;
        [SerializeField] private Renderer statusIndicatorRenderer;

        private bool isActivatedOrBroken;

        public bool IsActivated => isActivatedOrBroken;

        public void RestoreFromCheckpoint(bool savedActivated)
        {
            isActivatedOrBroken = savedActivated;
            UpdateIndicatorColor();
        }

        private void Start()
        {
            UpdateIndicatorColor();
        }

        public string GetInteractPrompt()
        {
            if (isActivatedOrBroken)
            {
                return $"{boxTitle} (Đã xử lý — Cửa Điện đã hoạt động)";
            }

            if (requireRepairItemsForInteract)
            {
                string req = requireWire ? "Cầu Chì + Dây Điện" : "Cầu Chì";
                return allowBreakWithWeapon
                    ? $"[E] Sửa/Lắp {boxTitle} (Cần {req}, hoặc dùng Dao/Súng phá)"
                    : $"[E] Sửa/Lắp {boxTitle} (Cần {req})";
            }

            return $"[E] Phá / Kích hoạt {boxTitle}";
        }

        public void Interact(GameObject interactor)
        {
            if (isActivatedOrBroken)
            {
                GameHUDManager.Instance.ShowNotification("Hộp Cầu Chì đã được xử lý! Toàn bộ Cửa Điện Tầng 1 đã hoạt động.", 2.0f);
                return;
            }

            if (requireRepairItemsForInteract && interactor != null)
            {
                InventoryManager inv = interactor.GetComponent<InventoryManager>();
                bool hasFuse = inv != null && (inv.HasItem("item_fuse") || inv.HasCategoryExcluding(ItemCategory.Fuse, "item_generator_fuse"));
                bool hasWire = !requireWire || (inv != null && (inv.HasItem("item_wire") || inv.HasCategory(ItemCategory.Wire)));

                if (!hasFuse || !hasWire)
                {
                    string missing = (!hasFuse && !hasWire)
                        ? "Cầu Chì và Dây Điện"
                        : (!hasFuse ? "Cầu Chì" : "Dây Điện");
                    string tip = allowBreakWithWeapon ? " (Hoặc dùng Dao/Súng phá trực tiếp!)" : string.Empty;
                    GameHUDManager.Instance.ShowNotification($"Thiếu {missing} để xử lý {boxTitle}!{tip}", 2.8f);
                    return;
                }

                // Tiêu hao vật phẩm sửa chữa khi lắp vào hộp cầu chì (kể cả khi itemId không đặt cứng là item_fuse)
                if (!inv.ConsumeItemCount("item_fuse", 1))
                {
                    inv.ConsumeFirstOfCategoryExcluding(ItemCategory.Fuse, "item_generator_fuse");
                }
                if (requireWire && !inv.ConsumeItemCount("item_wire", 1))
                {
                    inv.ConsumeFirstOfCategory(ItemCategory.Wire);
                }
            }

            ActivatePowerAndUnlockElectricDoors("Đã lắp Cầu Chì vào Hộp Cầu Chì Tầng 1!");
        }

        public void TriggerBreakByWeapon(string weaponName)
        {
            if (isActivatedOrBroken || !allowBreakWithWeapon) return;

            ActivatePowerAndUnlockElectricDoors($"Đã phá hỏng cầu chì bằng {weaponName}!");
        }

        private void ActivatePowerAndUnlockElectricDoors(string reasonText)
        {
            isActivatedOrBroken = true;
            DoorController.SetElectricPowerUnlocked(true);
            UpdateIndicatorColor();
            AudioManager.Instance.PlayFusePlace(transform.position);

            GameHUDManager.Instance.ShowNotification($"{reasonText} Toàn bộ Cửa Điện (Electric Door) đã hoạt động!", 3.5f);
            QuestManager.Instance.OnElectricDoorRestored();

            GameEvents.RaiseNoiseEmitted(transform.position, 14f);
        }

        private void UpdateIndicatorColor()
        {
            if (statusIndicatorRenderer == null) return;

            Material mat = statusIndicatorRenderer.material;
            if (mat != null)
            {
                Color c = isActivatedOrBroken ? new Color(0.15f, 0.95f, 0.4f, 1f) : new Color(0.95f, 0.18f, 0.15f, 1f);
                if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", c);
                else mat.color = c;
            }
        }
    }
}
