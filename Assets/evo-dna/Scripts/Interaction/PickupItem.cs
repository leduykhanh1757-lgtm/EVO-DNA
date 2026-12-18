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
        [SerializeField] private string displayName = "Ống mẫu vật DNA";
        [SerializeField] private ItemCategory category = ItemCategory.SampleVial;
        [SerializeField] private int amount = 1;

        public string GetInteractPrompt()
        {
            return $"[E] Nhặt {displayName}";
        }

        public void Interact(GameObject interactor)
        {
            if (interactor == null) return;

            InventoryManager inv = interactor.GetComponent<InventoryManager>();
            if (inv == null) inv = interactor.AddComponent<InventoryManager>();

            // Chỉ xử lý hiệu ứng nhặt và ẩn vật phẩm khi InventoryManager xác nhận thêm thành công.
            if (!inv.AddItem(itemId, displayName, category, amount))
                return;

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
            else if (category == ItemCategory.USB)
            {
                GameHUDManager.Instance.ShowNotification(
                    $"Đã nhặt {displayName}! Bấm phím số [1-9] để đọc & trích xuất vào mục Tài liệu [Tab].",
                    3.2f);
            }
            else if (category != ItemCategory.Handgun && category != ItemCategory.Ammo)
            {
                GameHUDManager.Instance.ShowNotification(
                    "Đã nhặt: " + displayName,
                    2.0f);
            }
            gameObject.SetActive(false);
        }
    }
}
