using System;
using System.Collections.Generic;
using UnityEngine;
using EvoDNA.Player;
using EvoDNA.Combat;
using EvoDNA.Interaction;
using EvoDNA.UI;

namespace EvoDNA.Systems
{
    public enum ItemCategory
    {
        Medkit = 0,
        Knife = 1,
        Keycard = 2,
        Fuse = 3,
        SampleVial = 4,
        Chemical = 5,
        Tool = 6,
        Handgun = 7,
        Flashlight = 8,
        Wire = 9,
        USB = 10,
        Battery = 11
    }

    [Serializable]
    public struct InventoryEntry
    {
        public string itemId;
        public string displayName;
        public ItemCategory category;
        public int count;
    }

    public class InventoryManager : MonoBehaviour
    {
        [Header("Collected Items in Bag")]
        [SerializeField] private List<InventoryEntry> items = new List<InventoryEntry>();

        private readonly Dictionary<string, Stack<DraggableProp>> storedPropInstances = new Dictionary<string, Stack<DraggableProp>>();
        private List<InventoryEntry> savedCheckpointItems = new List<InventoryEntry>();
        private PlayerHealth playerHealth;
        private KnifeWeapon knifeWeapon;
        private HandgunWeapon handgunWeapon;
        private FlashlightController flashlightController;

        public event Action OnInventoryChanged;

        public IReadOnlyList<InventoryEntry> Items => items;

        public int TotalItemCount
        {
            get
            {
                int total = 0;
                for (int i = 0; i < items.Count; i++)
                {
                    total += items[i].count;
                }
                return total;
            }
        }

        private void Awake()
        {
            playerHealth = GetComponent<PlayerHealth>();
            knifeWeapon = GetComponent<KnifeWeapon>();
            handgunWeapon = GetComponent<HandgunWeapon>();
            flashlightController = GetComponent<FlashlightController>();
        }

        private void Start()
        {
            NotifyChanged();
        }

        public void AddItem(string itemId, string displayName, ItemCategory category, int amount = 1)
        {
            if (category == ItemCategory.Battery && !CanAddBattery(amount))
            {
                return;
            }
            if (category == ItemCategory.Medkit && playerHealth != null)
            {
                playerHealth.AddMedkit(amount);
            }
            else if (category == ItemCategory.Knife && knifeWeapon != null)
            {
                knifeWeapon.PickupNewKnife();
            }
            else if (category == ItemCategory.Handgun && handgunWeapon != null)
            {
                handgunWeapon.UnlockHandgun();
            }
            else if (category == ItemCategory.Flashlight && flashlightController != null)
            {
                flashlightController.UnlockFlashlight();
            }
            else if (category == ItemCategory.Fuse)
            {
                QuestManager.Instance.OnPickedUpFuseBox();
            }

            for (int i = 0; i < items.Count; i++)
            {
                if (items[i].itemId == itemId)
                {
                    InventoryEntry updated = items[i];
                    updated.count += amount;
                    items[i] = updated;
                    NotifyChanged();
                    return;
                }
            }

            items.Add(new InventoryEntry
            {
                itemId = itemId,
                displayName = displayName,
                category = category,
                count = amount
            });
            NotifyChanged();
        }

        public void StoreCarriedProp(DraggableProp prop)
        {
            if (prop == null) return;

            string id = prop.ItemId;
            if (!storedPropInstances.TryGetValue(id, out Stack<DraggableProp> stack))
            {
                stack = new Stack<DraggableProp>();
                storedPropInstances[id] = stack;
            }
            stack.Push(prop);

            AddItem(id, prop.PropName, prop.Category, 1);
        }

        public bool HasStoredPropInstance(string itemId)
        {
            return storedPropInstances.TryGetValue(itemId, out Stack<DraggableProp> stack) && stack.Count > 0;
        }

        public DraggableProp TakeOutStoredProp(string itemId)
        {
            if (!storedPropInstances.TryGetValue(itemId, out Stack<DraggableProp> stack) || stack.Count == 0)
            {
                return null;
            }

            DraggableProp prop = stack.Pop();
            ConsumeItemCount(itemId, 1);
            return prop;
        }

        public bool TryUseItemFromBag(string itemId, out DraggableProp retrievedProp)
        {
            retrievedProp = null;

            for (int i = 0; i < items.Count; i++)
            {
                if (items[i].itemId != itemId || items[i].count <= 0) continue;

                InventoryEntry entry = items[i];

                // Nếu là Hộp Thuốc -> Hồi máu trực tiếp
                if (entry.category == ItemCategory.Medkit && playerHealth != null)
                {
                    if (playerHealth.TryHeal())
                    {
                        ConsumeItemCount(itemId, 1);
                        return true;
                    }

                    GameHUDManager.Instance.ShowNotification("Máu đã đầy hoặc đang bị quái tấn công!", 1.8f);
                    return false;
                }

                // Nếu là vật thể 3D cất từ màn chơi (Bình gas, Lọ hóa chất, Ghế...) -> Lấy ra tay lại
                if (HasStoredPropInstance(itemId))
                {
                    retrievedProp = TakeOutStoredProp(itemId);
                    if (retrievedProp != null)
                    {
                        GameHUDManager.Instance.ShowNotification($"Đã lấy {entry.displayName} ra tay.", 1.5f);
                        return true;
                    }
                }

                // Nếu là USB dữ liệu -> Xem thông tin giải mã & kích hoạt manh mối nhiệm vụ
                if (entry.category == ItemCategory.USB)
                {
                    bool hasFuse = HasCategory(ItemCategory.Fuse) || HasItem("item_fuse");
                    QuestManager.Instance.OnReadUsbClue(hasFuse);
                    GameHUDManager.Instance.ShowNotification(
                        "[USB Dữ Liệu] Ghi chú giải mã: Mã phòng khóa từ '97805' | Cần lắp Cầu Chì Tầng 1 để cấp điện cho toàn bộ Electric Door!",
                        5.0f);
                    return false;
                }

                if (entry.category == ItemCategory.Flashlight)
                {
                    bool hasUV = flashlightController != null &&
                                 flashlightController.HasUVUpgrade;

                    GameHUDManager.Instance.ShowNotification(
                        hasUV
                            ? "[Q] Bật/Tắt đèn | [V] Chuyển UV"
                            : "[Q] Bật/Tắt đèn | UV chưa được nâng cấp",
                        5.0f);

                    return true;
                }

                if (entry.category == ItemCategory.Battery)
                {
                    GameHUDManager.Instance.ShowNotification(
                        "Pin được tự động lắp và thay thế. Thời lượng: 300 giây thường hoặc 150 giây UV.",
                        5.0f);

                    return true;
                }

                if (entry.category == ItemCategory.Fuse)
                {
                    GameHUDManager.Instance.ShowNotification("Hộp Cầu Chì: Mang lại gần Cửa Điện (Electric Door) rồi bấm [F] để gắn & giải đố nối dây màu!", 3.5f);
                    return false;
                }

                GameHUDManager.Instance.ShowNotification($"{entry.displayName} là vật phẩm nhiệm vụ (tự dùng khi mở cửa/giải đố).", 2.0f);
                return false;
            }

            return false;
        }

        public bool ConsumeItemCount(string itemId, int amount = 1)
        {
            for (int i = 0; i < items.Count; i++)
            {
                if (items[i].itemId == itemId && items[i].count >= amount)
                {
                    InventoryEntry updated = items[i];
                    updated.count -= amount;
                    if (updated.count <= 0)
                    {
                        items.RemoveAt(i);
                    }
                    else
                    {
                        items[i] = updated;
                    }
                    NotifyChanged();
                    return true;
                }
            }
            return false;
        }

        public const int MaxBatteryCount = 3;

        public bool CanAddBattery(int amount = 1)
        {
            return amount > 0 &&
                   GetBatteryCount() + amount <= MaxBatteryCount;
        }

        public int GetBatteryCount()
        {
            int total = 0;

            for (int i = 0; i < items.Count; i++)
            {
                if (items[i].category == ItemCategory.Battery)
                {
                    total += items[i].count;
                }
            }

            return total;
        }

        public bool TryConsumeBattery()
        {
            for (int i = 0; i < items.Count; i++)
            {
                if (items[i].category == ItemCategory.Battery
                    && items[i].count > 0)
                {
                    return ConsumeItemCount(items[i].itemId, 1);
                }
            }

            return false;
        }

        public bool HasCategory(ItemCategory targetCategory)
        {
            for (int i = 0; i < items.Count; i++)
            {
                if (items[i].count > 0 && items[i].category == targetCategory)
                {
                    return true;
                }
            }
            return false;
        }

        public bool HasItem(string itemKey)
        {
            for (int i = 0; i < items.Count; i++)
            {
                if (items[i].count > 0 &&
                    (string.Equals(items[i].itemId, itemKey, StringComparison.OrdinalIgnoreCase) ||
                     string.Equals(items[i].displayName, itemKey, StringComparison.OrdinalIgnoreCase)))
                {
                    return true;
                }
            }
            return false;
        }

        public void SaveInventoryAtCheckpoint()
        {
            savedCheckpointItems = new List<InventoryEntry>(items);
        }

        public void RestoreInventoryOnDeath()
        {
            items = new List<InventoryEntry>(savedCheckpointItems);
            NotifyChanged();
        }

        private void NotifyChanged()
        {
            OnInventoryChanged?.Invoke();
            if (GameHUDManager.HasInstance)
            {
                GameHUDManager.Instance.RefreshInventoryUI(this);
            }
        }
    }
}
