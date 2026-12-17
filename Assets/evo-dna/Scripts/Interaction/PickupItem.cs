using UnityEngine;
using EvoDNA.Audio;
using EvoDNA.Systems;
using EvoDNA.UI;

namespace EvoDNA.Interaction
{
    public class PickupItem : MonoBehaviour, IInteractable
    {
        [Header("Item Info")]
        [SerializeField] private string itemId = "sample_vial";
        [SerializeField] private string displayName = "Ống Mẫu Vật DNA";
        [SerializeField] private ItemCategory category = ItemCategory.SampleVial;
        [SerializeField] private int amount = 1;

        public void ConfigureItem(string id, string nameDisplay, ItemCategory itemCategory, int qty = 1)
        {
            itemId = id;
            displayName = nameDisplay;
            category = itemCategory;
            amount = Mathf.Max(1, qty);
        }

        public string GetInteractPrompt()
        {
            return $"[E] Nhặt {displayName}";
        }

        public void Interact(GameObject interactor)
        {
            if (interactor == null) return;

            InventoryManager inv = interactor.GetComponent<InventoryManager>();
            if (inv == null) inv = interactor.AddComponent<InventoryManager>();

            if (category == ItemCategory.Battery && !inv.CanAddBattery(amount))
            {
                GameHUDManager.Instance.ShowNotification(
                    "Túi đồ đã có tối đa 3 viên pin!", 2.0f);
                return;
            }

            // Túi không nhận được -> giữ nguyên vật phẩm trong Scene, không tính là đã nhặt
            if (!inv.CanAddItem(itemId, category, amount))
            {
                GameHUDManager.Instance.ShowNotification(
                    "Hành trang đã đầy hoặc đạt giới hạn vật phẩm này!", 2.2f);
                return;
            }

            inv.AddItem(itemId, displayName, category, amount);
            QuestManager.Instance.OnItemPickedUp(itemId);
            AudioManager.Instance.PlayItemPickup();
            if (category == ItemCategory.Battery)
            {
                if (!inv.HasCategory(ItemCategory.Flashlight))
                {
                    GameHUDManager.Instance.ShowNotification(
                        "Đã nhặt viên pin! Hãy tìm đèn pin để sử dụng.",
                        4.0f);
                }
                else
                {
                    GameHUDManager.Instance.ShowNotification(
                        "Đã nhặt viên pin! Pin sẽ được tự động lắp hoặc dùng để thay thế.",
                        4.0f);
                }
            }
            else if (category == ItemCategory.Flashlight)
            {
                if (inv.GetBatteryCount() > 0)
                {
                    GameHUDManager.Instance.ShowNotification(
                        "Đã nhặt đèn pin! Hệ thống sẽ tự động lắp pin.",
                        4.0f);
                }
                else
                {
                    GameHUDManager.Instance.ShowNotification(
                        "Đã nhặt đèn pin! Hãy tìm viên pin để sử dụng.",
                        4.0f);
                }
            }
            else
            {
                GameHUDManager.Instance.ShowNotification(
                    "Đã nhặt: " + displayName,
                    2.0f);
            }
            gameObject.SetActive(false);
        }
    }
}
