using UnityEngine;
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
            return $"[F] Nhặt {displayName}";
        }

        public void Interact(GameObject interactor)
        {
            if (interactor == null) return;

            InventoryManager inv = interactor.GetComponent<InventoryManager>();
            if (inv == null) inv = interactor.AddComponent<InventoryManager>();

            inv.AddItem(itemId, displayName, category, amount);
            GameHUDManager.Instance.ShowNotification($"Đã cất vào Túi đồ: {displayName}", 1.8f);
            gameObject.SetActive(false);
        }
    }
}
