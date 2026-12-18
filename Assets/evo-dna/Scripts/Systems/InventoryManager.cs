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
        Battery = 11,
        Bandage = 12,
        Ammo = 13
    }

    [Serializable]
    public struct InventoryEntry
    {
        public string itemId;
        public string displayName;
        public ItemCategory category;
        public int count;
    }

    [Serializable]
    public struct CollectedDocument
    {
        public string documentId;
        public string title;
        public string content;
        public Sprite previewImage;
    }

    public class InventoryManager : MonoBehaviour
    {
        public const int MaxHotbarSlots = 9;
        public const int MaxBatteryCount = 3;
        public const int MaxMedkitCount = 3;
        public const int MaxBandageCount = 3;
        public const int MaxChemicalCount = 2;
        public const int MaxAmmoCount = 30;

        [Header("Collected Items in 9-Slot Hotbar (GDD)")]
        [SerializeField] private List<InventoryEntry> items = new List<InventoryEntry>();

        [Header("Collected Documents / Lore (Không chiếm 9 ô chính)")]
        [SerializeField] private List<CollectedDocument> documents = new List<CollectedDocument>();

        private readonly Dictionary<string, Stack<DraggableProp>> storedPropInstances = new Dictionary<string, Stack<DraggableProp>>();
        private List<InventoryEntry> savedCheckpointItems = new List<InventoryEntry>();
        private List<CollectedDocument> savedCheckpointDocuments = new List<CollectedDocument>();
        private readonly Dictionary<string, List<DraggableProp>> savedCheckpointStoredProps = new Dictionary<string, List<DraggableProp>>();
        private PlayerHealth playerHealth;
        private KnifeWeapon knifeWeapon;
        private HandgunWeapon handgunWeapon;
        private FlashlightController flashlightController;

        public int SelectedHotbarIndex { get; private set; } = -1;

        public event Action OnInventoryChanged;

        public IReadOnlyList<InventoryEntry> Items => items;
        public IReadOnlyList<CollectedDocument> Documents => documents;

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

        public bool CanAddItem(string itemId, ItemCategory category, int amount = 1)
        {
            if (amount <= 0) return false;
            if (category == ItemCategory.Battery && !CanAddBattery(amount)) return false;
            if (category == ItemCategory.Medkit && GetCategoryCount(ItemCategory.Medkit) + amount > MaxMedkitCount) return false;
            if (category == ItemCategory.Bandage && GetCategoryCount(ItemCategory.Bandage) + amount > MaxBandageCount) return false;
            if (category == ItemCategory.Chemical && GetCategoryCount(ItemCategory.Chemical) + amount > MaxChemicalCount) return false;
            if (category == ItemCategory.Ammo && GetCategoryCount(ItemCategory.Ammo) + amount > MaxAmmoCount) return false;

            for (int i = 0; i < items.Count; i++)
            {
                if (items[i].itemId == itemId) return true;
            }

            return items.Count < MaxHotbarSlots;
        }

        public bool AddItem(string itemId, string displayName, ItemCategory category, int amount = 1)
        {
            if (!CanAddItem(itemId, category, amount))
            {
                if (category == ItemCategory.Battery)
                {
                    GameHUDManager.Instance.ShowNotification("Túi đồ đã có tối đa 3 viên pin!", 2.0f);
                }
                else
                {
                    GameHUDManager.Instance.ShowNotification("Hành trang đã đầy hoặc đạt giới hạn vật phẩm này!", 2.2f);
                }
                return false;
            }

            if (category == ItemCategory.Medkit && playerHealth != null)
            {
                playerHealth.AddMedkit(amount);
            }
            else if (category == ItemCategory.Bandage && playerHealth != null)
            {
                playerHealth.AddBandage(amount);
            }
            else if (category == ItemCategory.Ammo && handgunWeapon != null)
            {
                handgunWeapon.AddAmmo(amount);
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
                    return true;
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
            return true;
        }

        public void AddDocument(string docId, string title, string content, Sprite previewImage = null)
        {
            if (string.IsNullOrEmpty(docId)) return;
            if (previewImage == null)
            {
                previewImage = GameHUDManager.ResolveDocumentSprite(docId);
            }
            else
            {
                GameHUDManager.RegisterDocumentSprite(docId, previewImage);
            }

            for (int i = 0; i < documents.Count; i++)
            {
                if (string.Equals(documents[i].documentId, docId, StringComparison.OrdinalIgnoreCase))
                {
                    if (previewImage != null && documents[i].previewImage == null)
                    {
                        CollectedDocument updated = documents[i];
                        updated.previewImage = previewImage;
                        documents[i] = updated;
                        NotifyChanged();
                    }
                    return;
                }
            }

            documents.Add(new CollectedDocument
            {
                documentId = docId,
                title = title,
                content = content,
                previewImage = previewImage
            });

            GameEvents.RaiseDocumentCollected(docId, title);
            NotifyChanged();
        }

        public bool HasDocument(string docId)
        {
            for (int i = 0; i < documents.Count; i++)
            {
                if (string.Equals(documents[i].documentId, docId, StringComparison.OrdinalIgnoreCase))
                {
                    return true;
                }
            }
            return false;
        }

        public void SetSelectedHotbarIndex(int slotIndex)
        {
            SelectedHotbarIndex = Mathf.Clamp(slotIndex, -1, MaxHotbarSlots - 1);
            NotifyChanged();
        }

        public void StoreCarriedProp(DraggableProp prop)
        {
            if (prop == null) return;

            string id = prop.ItemId;
            if (!CanAddItem(id, prop.Category, 1))
            {
                GameHUDManager.Instance.ShowNotification("Hành trang 9 ô đã đầy!", 2.0f);
                return;
            }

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
            ConsumeItemCountInternal(itemId, 1, discardStoredProps: false);
            return prop;
        }

        public DraggableProp TryTakeSelectedThrowableProp()
        {
            if (SelectedHotbarIndex >= 0 && SelectedHotbarIndex < items.Count)
            {
                string id = items[SelectedHotbarIndex].itemId;
                if (HasStoredPropInstance(id))
                {
                    return TakeOutStoredProp(id);
                }
            }

            // Nếu ô đang chọn không phải đồ ném, tự tìm bình hóa chất / chai lọ đầu tiên trong túi
            for (int i = 0; i < items.Count; i++)
            {
                if ((items[i].category == ItemCategory.Chemical || items[i].category == ItemCategory.Tool) &&
                    HasStoredPropInstance(items[i].itemId))
                {
                    return TakeOutStoredProp(items[i].itemId);
                }
            }

            return null;
        }

        public bool TryUseItemFromBag(string itemId, out DraggableProp retrievedProp)
        {
            retrievedProp = null;

            for (int i = 0; i < items.Count; i++)
            {
                if (items[i].itemId != itemId || items[i].count <= 0) continue;

                SelectedHotbarIndex = i;
                InventoryEntry entry = items[i];

                // Bộ sơ cứu (+50 HP, 3s)
                if (entry.category == ItemCategory.Medkit && playerHealth != null)
                {
                    return playerHealth.TryHealSpecific(useMedkit: true);
                }

                // Băng gạc (+25 HP, 1.5s)
                if (entry.category == ItemCategory.Bandage && playerHealth != null)
                {
                    return playerHealth.TryHealSpecific(useMedkit: false);
                }

                // Dao sinh tồn -> Rút / Cất
                if (entry.category == ItemCategory.Knife && knifeWeapon != null)
                {
                    knifeWeapon.ToggleEquip();
                    NotifyChanged();
                    return true;
                }

                // Súng lục -> Rút / Cất
                if (entry.category == ItemCategory.Handgun && handgunWeapon != null)
                {
                    handgunWeapon.ToggleEquip();
                    NotifyChanged();
                    return true;
                }

                // USB dữ liệu -> Xem thông tin giải mã, lưu vĩnh viễn vào mục Tài liệu [Tab] và xóa khỏi 9 ô hành trang
                if (entry.category == ItemCategory.USB)
                {
                    bool hasFuse = HasCategoryExcluding(ItemCategory.Fuse, "item_generator_fuse") || HasItem("item_fuse");
                    QuestManager.Instance.OnReadUsbClue(hasFuse);
                    string usbBody = "DỮ LIỆU TRÍCH XUẤT TỪ USB BẢO MẬT\n\n" +
                                     "- Mã mở khóa cửa phòng thí nghiệm sơ cấp: 97805\n" +
                                     "- Hệ thống Cửa Điện Tầng 1 đã bị ngắt mạch an toàn. Cần tìm Hộp Cầu Chì và nối lại mạch màu trực tiếp tại Cửa Điện để khôi phục hoạt động.";
                    Sprite usbSprite = GameHUDManager.ResolveDocumentSprite("doc_usb_security");
                    AddDocument("doc_usb_security", "Dữ Liệu USB Bảo Mật", usbBody, usbSprite);
                    ConsumeItemCount(itemId, 1);
                    GameHUDManager.Instance.OpenDocumentViewer("Dữ Liệu USB Bảo Mật", usbBody, usbSprite);
                    GameHUDManager.Instance.ShowNotification("Đã trích xuất dữ liệu USB vào mục Tài liệu [Tab] và gỡ USB khỏi hành trang.", 2.8f);
                    return true;
                }

                // Tài liệu lẻ lỡ cất vào 9 ô hành trang -> Chuyển sang mục Tài liệu [Tab] và giải phóng slot
                if (!string.IsNullOrEmpty(entry.itemId) && entry.itemId.StartsWith("doc_", StringComparison.OrdinalIgnoreCase))
                {
                    Sprite docSprite = GameHUDManager.ResolveDocumentSprite(entry.itemId);
                    string docTitle = string.IsNullOrEmpty(entry.displayName) ? "Tài Liệu Mật" : entry.displayName;
                    string docBody = $"Tài liệu đã được lưu vào mục Tài liệu [Tab]: {docTitle}.";
                    AddDocument(entry.itemId, docTitle, docBody, docSprite);
                    ConsumeItemCount(itemId, 1);
                    GameHUDManager.Instance.OpenDocumentViewer(docTitle, docBody, docSprite);
                    return true;
                }

                // Vật thể 3D cất từ màn chơi (Bình hóa chất, chai lọ...) -> Lấy ra tay
                if (HasStoredPropInstance(itemId))
                {
                    retrievedProp = TakeOutStoredProp(itemId);
                    if (retrievedProp != null)
                    {
                        GameHUDManager.Instance.ShowNotification($"Đã lấy {entry.displayName} ra tay ([G] Ném | [E] Đặt xuống).", 1.8f);
                        return true;
                    }
                }

                if (entry.category == ItemCategory.Flashlight)
                {
                    bool hasUV = flashlightController != null && flashlightController.HasUVUpgrade;
                    GameHUDManager.Instance.ShowNotification(
                        hasUV ? "[Q] Bật/Tắt đèn pin | [V] Chuyển chế độ UV" : "[Q] Bật/Tắt đèn pin | UV chưa được nâng cấp",
                        3.5f);
                    NotifyChanged();
                    return true;
                }

                if (entry.category == ItemCategory.Battery)
                {
                    GameHUDManager.Instance.ShowNotification(
                        "Pin được tự động lắp khi bật đèn pin. Thời lượng: 180s đèn thường hoặc 90s đèn UV.",
                        3.5f);
                    return true;
                }

                if (entry.category == ItemCategory.Fuse)
                {
                    GameHUDManager.Instance.ShowNotification("Hộp Cầu Chì: Mang lại gần Cửa Điện (Electric Door) rồi bấm [E] để gắn & giải đố nối dây màu!", 3.2f);
                    return false;
                }

                GameHUDManager.Instance.ShowNotification($"{entry.displayName} là vật phẩm nhiệm vụ (tự dùng khi mở cửa/giải đố).", 2.0f);
                return false;
            }

            return false;
        }

        public bool ReplaceItem(string oldItemId, string newItemId, string newDisplayName, ItemCategory newCategory)
        {
            for (int i = 0; i < items.Count; i++)
            {
                if (string.Equals(items[i].itemId, oldItemId, StringComparison.OrdinalIgnoreCase))
                {
                    items[i] = new InventoryEntry
                    {
                        itemId = newItemId,
                        displayName = newDisplayName,
                        category = newCategory,
                        count = 1
                    };
                    NotifyChanged();
                    return true;
                }
            }

            AddItem(newItemId, newDisplayName, newCategory, 1);
            return true;
        }

        public bool ConsumeFirstOfCategory(ItemCategory category)
        {
            return ConsumeFirstOfCategoryExcluding(category, null);
        }

        public bool ConsumeFirstOfCategoryExcluding(ItemCategory category, string excludedItemId)
        {
            for (int i = 0; i < items.Count; i++)
            {
                if (items[i].category == category && items[i].count > 0)
                {
                    if (!string.IsNullOrEmpty(excludedItemId) &&
                        string.Equals(items[i].itemId, excludedItemId, StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }
                    return ConsumeItemCount(items[i].itemId, 1);
                }
            }
            return false;
        }

        public bool HasCategoryExcluding(ItemCategory category, string excludedItemId)
        {
            for (int i = 0; i < items.Count; i++)
            {
                if (items[i].category == category && items[i].count > 0)
                {
                    if (!string.IsNullOrEmpty(excludedItemId) &&
                        string.Equals(items[i].itemId, excludedItemId, StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }
                    return true;
                }
            }
            return false;
        }

        public bool ConsumeItemByKey(string itemKey, int amount = 1)
        {
            if (string.IsNullOrEmpty(itemKey) || amount <= 0) return false;
            for (int i = 0; i < items.Count; i++)
            {
                if (items[i].count >= amount &&
                    (string.Equals(items[i].itemId, itemKey, StringComparison.OrdinalIgnoreCase) ||
                     string.Equals(items[i].displayName, itemKey, StringComparison.OrdinalIgnoreCase)))
                {
                    return ConsumeItemCount(items[i].itemId, amount);
                }
            }
            return false;
        }

        public int ConsumeCategoryAmount(ItemCategory category, int amount)
        {
            if (amount <= 0) return 0;

            int remaining = amount;
            int consumedTotal = 0;

            for (int i = 0; i < items.Count && remaining > 0; )
            {
                if (items[i].category != category || items[i].count <= 0)
                {
                    i++;
                    continue;
                }

                int take = Mathf.Min(remaining, items[i].count);
                string consumedId = items[i].itemId;
                InventoryEntry updated = items[i];
                updated.count -= take;
                remaining -= take;
                consumedTotal += take;

                DiscardStoredPropRefs(consumedId, take);

                if (updated.count <= 0)
                {
                    RemoveItemAtAndAdjustSelection(i);
                }
                else
                {
                    items[i] = updated;
                    i++;
                }
            }

            if (consumedTotal > 0)
            {
                NotifyChanged();
            }

            return consumedTotal;
        }

        public bool ConsumeItemCount(string itemId, int amount = 1)
        {
            return ConsumeItemCountInternal(itemId, amount, discardStoredProps: true);
        }

        private bool ConsumeItemCountInternal(string itemId, int amount, bool discardStoredProps)
        {
            if (string.IsNullOrEmpty(itemId) || amount <= 0) return false;

            for (int i = 0; i < items.Count; i++)
            {
                if (string.Equals(items[i].itemId, itemId, StringComparison.OrdinalIgnoreCase) && items[i].count >= amount)
                {
                    string exactId = items[i].itemId;
                    InventoryEntry updated = items[i];
                    updated.count -= amount;

                    if (discardStoredProps)
                    {
                        DiscardStoredPropRefs(exactId, amount);
                    }

                    if (updated.count <= 0)
                    {
                        RemoveItemAtAndAdjustSelection(i);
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

        private void RemoveItemAtAndAdjustSelection(int index)
        {
            items.RemoveAt(index);
            if (SelectedHotbarIndex == index)
            {
                SelectedHotbarIndex = -1;
            }
            else if (SelectedHotbarIndex > index)
            {
                SelectedHotbarIndex--;
            }
        }

        private void DiscardStoredPropRefs(string itemId, int count)
        {
            if (string.IsNullOrEmpty(itemId) || count <= 0) return;
            if (!storedPropInstances.TryGetValue(itemId, out Stack<DraggableProp> stack) || stack == null) return;

            for (int c = 0; c < count && stack.Count > 0; c++)
            {
                stack.Pop();
            }
        }

        public int GetCategoryCount(ItemCategory category)
        {
            int total = 0;
            for (int i = 0; i < items.Count; i++)
            {
                if (items[i].category == category)
                {
                    total += items[i].count;
                }
            }
            return total;
        }

        public bool CanAddBattery(int amount = 1)
        {
            return amount > 0 && GetBatteryCount() + amount <= MaxBatteryCount;
        }

        public int GetBatteryCount()
        {
            return GetCategoryCount(ItemCategory.Battery);
        }

        public bool TryConsumeBattery()
        {
            return ConsumeFirstOfCategory(ItemCategory.Battery);
        }

        public bool HasCategory(ItemCategory targetCategory)
        {
            return GetCategoryCount(targetCategory) > 0;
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
            savedCheckpointDocuments = new List<CollectedDocument>(documents);
            savedCheckpointStoredProps.Clear();
            foreach (KeyValuePair<string, Stack<DraggableProp>> kv in storedPropInstances)
            {
                if (kv.Value != null && kv.Value.Count > 0)
                {
                    savedCheckpointStoredProps[kv.Key] = new List<DraggableProp>(kv.Value);
                }
            }
        }

        public void RestoreInventoryOnDeath()
        {
            items = new List<InventoryEntry>(savedCheckpointItems);
            documents = new List<CollectedDocument>(savedCheckpointDocuments);
            storedPropInstances.Clear();
            foreach (KeyValuePair<string, List<DraggableProp>> kv in savedCheckpointStoredProps)
            {
                Stack<DraggableProp> stack = new Stack<DraggableProp>();
                // Đẩy ngược lại để giữ đúng thứ tự LIFO ban đầu
                for (int i = kv.Value.Count - 1; i >= 0; i--)
                {
                    if (kv.Value[i] != null) stack.Push(kv.Value[i]);
                }
                if (stack.Count > 0)
                {
                    storedPropInstances[kv.Key] = stack;
                }
            }
            SelectedHotbarIndex = -1;
            NotifyChanged();
        }

        public void ApplyLoadedSaveData(List<InventoryEntry> loadedItems, List<CollectedDocument> loadedDocuments)
        {
            items = loadedItems != null ? new List<InventoryEntry>(loadedItems) : new List<InventoryEntry>();
            documents = loadedDocuments != null ? new List<CollectedDocument>(loadedDocuments) : new List<CollectedDocument>();
            for (int i = 0; i < documents.Count; i++)
            {
                if (documents[i].previewImage == null && !string.IsNullOrEmpty(documents[i].documentId))
                {
                    CollectedDocument restored = documents[i];
                    restored.previewImage = GameHUDManager.ResolveDocumentSprite(restored.documentId);
                    documents[i] = restored;
                }
            }
            storedPropInstances.Clear();
            RelinkStoredPropsAfterLoad();
            SelectedHotbarIndex = -1;
            SaveInventoryAtCheckpoint();
            NotifyChanged();
        }

        /// <summary>
        /// File lưu chỉ ghi ô trong túi, không ghi vật thật đang cất. Sau khi tải, gắn lại mỗi ô
        /// với vật DraggableProp đang ẩn cùng ItemId (SaveManager đã khôi phục đồ vật trước túi đồ),
        /// để vẫn lấy ra / ném được.
        /// </summary>
        private void RelinkStoredPropsAfterLoad()
        {
            DraggableProp[] allProps = FindObjectsByType<DraggableProp>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            HashSet<DraggableProp> used = new HashSet<DraggableProp>();

            for (int i = 0; i < items.Count; i++)
            {
                string id = items[i].itemId;
                int needed = items[i].count;
                if (string.IsNullOrEmpty(id) || needed <= 0) continue;

                for (int p = 0; p < allProps.Length && needed > 0; p++)
                {
                    DraggableProp prop = allProps[p];
                    if (prop == null || used.Contains(prop)) continue;
                    if (prop.gameObject.activeSelf || !prop.CanStoreInInventory) continue;
                    if (!string.Equals(prop.ItemId, id, StringComparison.OrdinalIgnoreCase)) continue;

                    if (!storedPropInstances.TryGetValue(id, out Stack<DraggableProp> stack))
                    {
                        stack = new Stack<DraggableProp>();
                        storedPropInstances[id] = stack;
                    }
                    stack.Push(prop);
                    used.Add(prop);
                    needed--;
                }
            }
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
