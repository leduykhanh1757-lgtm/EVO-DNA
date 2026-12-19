using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using EvoDNA.AI;
using EvoDNA.Audio;
using EvoDNA.Combat;
using EvoDNA.Interaction;
using EvoDNA.Player;
using EvoDNA.UI;

namespace EvoDNA.Systems
{
    [Serializable]
    public class SaveSlotSummary
    {
        public int slotIndex;
        public bool exists;
        public string checkpointLabel;
        public string savedTimestamp;
        public float playTimeSeconds;
    }

    [Serializable]
    public class SaveGameData
    {
        public int slotIndex = 1;
        public string checkpointLabel = "CP0 - Phòng Khởi Đầu";
        public string savedTimestamp = "";
        public float playTimeSeconds;

        // Player vitals & transform
        public Vector3 playerPos;
        public Quaternion playerRot = Quaternion.identity;
        public float playerHealth = 100f;
        public int medkitCount;
        public int bandageCount;

        // Gear, weapons, battery & DNA
        public bool hasKnife;
        public int knifeDurability = 3;
        public bool hasHandgun;
        public int clipAmmo = 6;
        public int reserveAmmo = 12;
        public bool hasFlashlight;
        public bool hasUVUpgrade;
        public float batteryEnergy;
        public bool installedFirstBattery;
        public int dnaAbility;
        public bool parasiteSB5;

        // Inventory & documents
        public List<InventoryEntry> items = new List<InventoryEntry>();
        public List<CollectedDocument> documents = new List<CollectedDocument>();

        // World objects
        public bool electricPowerUnlocked;
        public bool serverLockdownLifted;
        public bool subjectZeroDefeated;
        public List<DoorSaveEntry> doors = new List<DoorSaveEntry>();
        public List<MonsterSaveEntry> monsters = new List<MonsterSaveEntry>();
        public List<PropSaveEntry> props = new List<PropSaveEntry>();
        public List<ActiveSaveEntry> pickups = new List<ActiveSaveEntry>();
        public List<FuseBoxSaveEntry> fuseBoxes = new List<FuseBoxSaveEntry>();
        public List<GeneratorSaveEntry> generators = new List<GeneratorSaveEntry>();
        public List<TriggerZoneSaveEntry> triggerZones = new List<TriggerZoneSaveEntry>();
        public List<LockdownSwitchSaveEntry> lockdownSwitches = new List<LockdownSwitchSaveEntry>();
        public List<ServerPuzzleSaveEntry> serverPuzzles = new List<ServerPuzzleSaveEntry>();

        // Quests
        public List<QuestSaveEntry> quests = new List<QuestSaveEntry>();
        public string visibleQuestId = "";
        public string visibleObjectiveText = "";
    }

    [Serializable] public class DoorSaveEntry { public string path; public bool isOpen; public bool isUnlocked; }
    [Serializable] public class MonsterSaveEntry { public string path; public Vector3 pos; public Quaternion rot; public float health; public bool isDead; public bool isDnaAbsorbed; public bool activeSelf; }
    [Serializable] public class PropSaveEntry { public string path; public Vector3 pos; public Quaternion rot; public bool activeSelf; }
    [Serializable] public class ActiveSaveEntry { public string path; public bool activeSelf; }
    [Serializable] public class FuseBoxSaveEntry { public string path; public bool isActivated; }
    [Serializable] public class GeneratorSaveEntry { public string path; public int installedFuses; public bool wireRepaired; public bool circuitCompleted; public bool powerRestored; }
    [Serializable] public class TriggerZoneSaveEntry { public string path; public bool hasTriggered; }
    [Serializable] public class LockdownSwitchSaveEntry { public string path; public bool isActivated; }
    [Serializable] public class ServerPuzzleSaveEntry { public string path; public int currentStepIndex; public bool isSequenceSolved; public bool isCardActivated; }
    [Serializable] public class QuestSaveEntry { public string questId; public int state; }

    /// <summary>
    /// Hệ thống Lưu/Tải JSON 3 Khe Lưu chuẩn GDD (Sprint 2.1):
    /// - Lưu đầy đủ vị trí, HP, trang bị, túi đồ, tài liệu, cửa, quái, vật phẩm, máy phát điện & nhiệm vụ ra ổ cứng.
    /// - Tự động lưu tại các mốc Checkpoint (CP1-CP4...) và cho phép lưu thủ công tại Trạm Safe Room (SR1/SR2).
    /// - Nút "Tiếp tục" trên Main Menu tự sáng lên khi có ít nhất 1 khe lưu tồn tại.
    /// </summary>
    public class SaveManager : MonoBehaviour
    {
        public const int MaxSlots = 3;
        private const string PrefLastSlot = "EvoDNA_LastSaveSlot";

        private static SaveManager instance;

        public static bool HasInstance => instance != null;

        public static SaveManager Instance
        {
            get
            {
                if (instance == null)
                {
                    instance = FindFirstObjectByType<SaveManager>();
                    if (instance == null)
                    {
                        GameObject go = new GameObject("EvoDNA_SaveManager");
                        instance = go.AddComponent<SaveManager>();
                    }
                }
                return instance;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            instance = null;
        }

        private int activeSlotIndex = 1;
        private float sessionPlayTimeSeconds;

        public int ActiveSlotIndex => activeSlotIndex;
        public float TotalPlayTimeSeconds => sessionPlayTimeSeconds;

        private string SaveDirectoryPath => Path.Combine(Application.persistentDataPath, "EvoDNA_Saves");

        private void Awake()
        {
            if (instance != null && instance != this)
            {
                Destroy(gameObject);
                return;
            }
            instance = this;
            activeSlotIndex = Mathf.Clamp(PlayerPrefs.GetInt(PrefLastSlot, 1), 1, MaxSlots);
        }

        private void Update()
        {
            if (!GameFlowManager.IsGameplayBlocked)
            {
                sessionPlayTimeSeconds += Time.deltaTime;
            }
        }

        public void SetActiveSlot(int slotIndex)
        {
            activeSlotIndex = Mathf.Clamp(slotIndex, 1, MaxSlots);
            PlayerPrefs.SetInt(PrefLastSlot, activeSlotIndex);
            PlayerPrefs.Save();
        }

        public void ResetPlayTimeForNewGame()
        {
            sessionPlayTimeSeconds = 0f;
            // Chọn khe trống đầu tiên nếu có, tránh ghi đè nhầm khe cũ của người chơi
            for (int s = 1; s <= MaxSlots; s++)
            {
                if (!SlotExists(s))
                {
                    SetActiveSlot(s);
                    return;
                }
            }
        }

        public string GetSlotFilePath(int slotIndex)
        {
            int clamped = Mathf.Clamp(slotIndex, 1, MaxSlots);
            return Path.Combine(SaveDirectoryPath, $"slot_{clamped}.json");
        }

        public bool SlotExists(int slotIndex)
        {
            return File.Exists(GetSlotFilePath(slotIndex));
        }

        public bool HasAnySave()
        {
            for (int s = 1; s <= MaxSlots; s++)
            {
                if (SlotExists(s)) return true;
            }
            return false;
        }

        public int GetMostRecentSlotIndex()
        {
            int last = Mathf.Clamp(PlayerPrefs.GetInt(PrefLastSlot, 1), 1, MaxSlots);
            if (SlotExists(last)) return last;
            for (int s = 1; s <= MaxSlots; s++)
            {
                if (SlotExists(s)) return s;
            }
            return 1;
        }

        public SaveSlotSummary GetSlotSummary(int slotIndex)
        {
            int clamped = Mathf.Clamp(slotIndex, 1, MaxSlots);
            SaveSlotSummary summary = new SaveSlotSummary
            {
                slotIndex = clamped,
                exists = false,
                checkpointLabel = "Khe trống",
                savedTimestamp = "--",
                playTimeSeconds = 0f
            };

            string path = GetSlotFilePath(clamped);
            if (!File.Exists(path)) return summary;

            try
            {
                string json = File.ReadAllText(path);
                SaveGameData data = JsonUtility.FromJson<SaveGameData>(json);
                if (data != null)
                {
                    summary.exists = true;
                    summary.checkpointLabel = string.IsNullOrEmpty(data.checkpointLabel) ? "Đã lưu" : data.checkpointLabel;
                    summary.savedTimestamp = string.IsNullOrEmpty(data.savedTimestamp) ? "--" : data.savedTimestamp;
                    summary.playTimeSeconds = data.playTimeSeconds;
                }
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[SaveManager] Không đọc được khe lưu {clamped}: {ex.Message}");
            }

            return summary;
        }

        public bool DeleteSlot(int slotIndex)
        {
            string path = GetSlotFilePath(slotIndex);
            if (!File.Exists(path)) return false;

            try
            {
                File.Delete(path);
                return true;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[SaveManager] Lỗi khi xóa khe lưu {slotIndex}: {ex.Message}");
                return false;
            }
        }

        public void AutoSaveActiveSlot(string checkpointLabel)
        {
            SaveToSlot(activeSlotIndex, checkpointLabel, notifyUser: false);
        }

        public bool SaveToSlot(int slotIndex, string checkpointLabel, bool notifyUser = true)
        {
            int clamped = Mathf.Clamp(slotIndex, 1, MaxSlots);
            SetActiveSlot(clamped);

            try
            {
                if (!Directory.Exists(SaveDirectoryPath))
                {
                    Directory.CreateDirectory(SaveDirectoryPath);
                }

                SaveGameData data = BuildCurrentSaveData(clamped, checkpointLabel);
                string json = JsonUtility.ToJson(data, prettyPrint: true);
                File.WriteAllText(GetSlotFilePath(clamped), json);

                if (notifyUser)
                {
                    if (AudioManager.HasInstance) AudioManager.Instance.PlayUiSaveGame();
                    if (GameHUDManager.HasInstance)
                    {
                        GameHUDManager.Instance.ShowNotification($"Đã lưu tiến trình vào Khe {clamped}: {checkpointLabel}", 2.8f);
                    }
                }

                return true;
            }
            catch (Exception ex)
            {
                Debug.LogError($"[SaveManager] Lỗi ghi file lưu khe {clamped}: {ex.Message}");
                return false;
            }
        }

        public bool LoadFromSlot(int slotIndex)
        {
            int clamped = Mathf.Clamp(slotIndex, 1, MaxSlots);
            string path = GetSlotFilePath(clamped);
            if (!File.Exists(path))
            {
                if (GameHUDManager.HasInstance)
                {
                    GameHUDManager.Instance.ShowNotification($"Khe lưu {clamped} đang trống!", 2.0f);
                }
                return false;
            }

            try
            {
                string json = File.ReadAllText(path);
                SaveGameData data = JsonUtility.FromJson<SaveGameData>(json);
                if (data == null) return false;

                SetActiveSlot(clamped);
                sessionPlayTimeSeconds = Mathf.Max(0f, data.playTimeSeconds);
                ApplySaveDataToScene(data);

                // Cập nhật luôn Checkpoint Snapshot trong RAM trùng khớp với dữ liệu vừa tải
                FirstPersonController fp = FindFirstObjectByType<FirstPersonController>();
                if (fp != null)
                {
                    CheckpointSnapshotManager.Instance.CaptureCheckpoint(data.checkpointLabel, data.playerPos, data.playerRot, showNotification: false);
                    EvoDNA.Interaction.DoorController.ResyncPlayerPresence(fp);
                }

                if (AudioManager.HasInstance) AudioManager.Instance.PlayUiSaveGame();
                if (GameHUDManager.HasInstance)
                {
                    GameHUDManager.Instance.ShowNotification($"Đã tải Khe {clamped}: {data.checkpointLabel}", 3.0f);
                }

                return true;
            }
            catch (Exception ex)
            {
                Debug.LogError($"[SaveManager] Lỗi đọc khe lưu {clamped}: {ex.Message}");
                return false;
            }
        }

        private SaveGameData BuildCurrentSaveData(int slotIndex, string checkpointLabel)
        {
            SaveGameData data = new SaveGameData
            {
                slotIndex = slotIndex,
                checkpointLabel = string.IsNullOrEmpty(checkpointLabel) ? "Đã lưu tiến trình" : checkpointLabel,
                savedTimestamp = DateTime.Now.ToString("dd/MM HH:mm"),
                playTimeSeconds = sessionPlayTimeSeconds,
                electricPowerUnlocked = DoorController.IsElectricPowerUnlocked,
                serverLockdownLifted = DoorController.IsServerRoomLockdownLifted,
                subjectZeroDefeated = DoorController.IsSubjectZeroDefeated
            };

            FirstPersonController player = FindFirstObjectByType<FirstPersonController>();
            if (player != null)
            {
                data.playerPos = player.transform.position;
                data.playerRot = player.transform.rotation;

                PlayerHealth health = player.GetComponent<PlayerHealth>();
                if (health != null)
                {
                    data.playerHealth = health.CurrentHealth > 0f ? health.CurrentHealth : health.MaxHealth;
                    data.medkitCount = health.MedkitCount;
                    data.bandageCount = health.BandageCount;
                }

                KnifeWeapon knife = player.GetComponent<KnifeWeapon>();
                if (knife != null)
                {
                    data.hasKnife = knife.HasKnife;
                    data.knifeDurability = knife.CurrentDurability;
                }

                HandgunWeapon handgun = player.GetComponent<HandgunWeapon>();
                if (handgun != null)
                {
                    data.hasHandgun = handgun.HasHandgun;
                    data.clipAmmo = handgun.CurrentClipAmmo;
                    data.reserveAmmo = handgun.ReserveAmmo;
                }

                FlashlightController fl = player.GetComponent<FlashlightController>();
                if (fl != null)
                {
                    data.hasFlashlight = fl.HasFlashlight;
                    data.hasUVUpgrade = fl.HasUVUpgrade;
                }

                FlashlightBattery bat = player.GetComponent<FlashlightBattery>();
                if (bat != null)
                {
                    data.batteryEnergy = bat.CurrentEnergy;
                    data.installedFirstBattery = bat.HasInstalledFirstBattery;
                }

                DNAAbilitySystem dna = player.GetComponent<DNAAbilitySystem>();
                if (dna != null)
                {
                    data.dnaAbility = (int)dna.CurrentAbility;
                    data.parasiteSB5 = dna.HasTriggeredFirstParasiteSB5;
                }

                InventoryManager inv = player.GetComponent<InventoryManager>();
                if (inv != null)
                {
                    data.items = new List<InventoryEntry>(inv.Items);
                    data.documents = new List<CollectedDocument>(inv.Documents);
                }
            }

            DoorController[] doors = FindObjectsByType<DoorController>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < doors.Length; i++)
            {
                if (doors[i] == null) continue;
                data.doors.Add(new DoorSaveEntry
                {
                    path = GetHierarchyPath(doors[i].transform),
                    isOpen = doors[i].IsOpen,
                    isUnlocked = doors[i].IsUnlocked
                });
            }

            MonsterAI[] monsters = FindObjectsByType<MonsterAI>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < monsters.Length; i++)
            {
                if (monsters[i] == null) continue;
                data.monsters.Add(new MonsterSaveEntry
                {
                    path = GetHierarchyPath(monsters[i].transform),
                    pos = monsters[i].transform.position,
                    rot = monsters[i].transform.rotation,
                    health = monsters[i].CurrentHealth,
                    isDead = monsters[i].IsDead,
                    isDnaAbsorbed = monsters[i].IsDnaAbsorbed,
                    activeSelf = monsters[i].gameObject.activeSelf
                });
            }

            DraggableProp[] props = FindObjectsByType<DraggableProp>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < props.Length; i++)
            {
                if (props[i] == null) continue;
                data.props.Add(new PropSaveEntry
                {
                    path = GetHierarchyPath(props[i].transform),
                    pos = props[i].transform.position,
                    rot = props[i].transform.rotation,
                    activeSelf = props[i].gameObject.activeSelf
                });
            }

            PickupItem[] pickups = FindObjectsByType<PickupItem>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < pickups.Length; i++)
            {
                if (pickups[i] == null) continue;
                data.pickups.Add(new ActiveSaveEntry { path = GetHierarchyPath(pickups[i].transform), activeSelf = pickups[i].gameObject.activeSelf });
            }

            UVUpgradePickup[] uvPickups = FindObjectsByType<UVUpgradePickup>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < uvPickups.Length; i++)
            {
                if (uvPickups[i] == null) continue;
                data.pickups.Add(new ActiveSaveEntry { path = GetHierarchyPath(uvPickups[i].transform), activeSelf = uvPickups[i].gameObject.activeSelf });
            }

            DocumentItem[] docs = FindObjectsByType<DocumentItem>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < docs.Length; i++)
            {
                if (docs[i] == null) continue;
                data.pickups.Add(new ActiveSaveEntry { path = GetHierarchyPath(docs[i].transform), activeSelf = docs[i].gameObject.activeSelf });
            }

            FuseBoxController[] fuseBoxes = FindObjectsByType<FuseBoxController>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < fuseBoxes.Length; i++)
            {
                if (fuseBoxes[i] == null) continue;
                data.fuseBoxes.Add(new FuseBoxSaveEntry { path = GetHierarchyPath(fuseBoxes[i].transform), isActivated = fuseBoxes[i].IsActivated });
            }

            GeneratorController[] generators = FindObjectsByType<GeneratorController>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < generators.Length; i++)
            {
                if (generators[i] == null) continue;
                data.generators.Add(new GeneratorSaveEntry
                {
                    path = GetHierarchyPath(generators[i].transform),
                    installedFuses = generators[i].InstalledFuses,
                    wireRepaired = generators[i].WireRepaired,
                    circuitCompleted = generators[i].CircuitCompleted,
                    powerRestored = generators[i].PowerRestored
                });
            }

            ObjectiveTriggerZone[] zones = FindObjectsByType<ObjectiveTriggerZone>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < zones.Length; i++)
            {
                if (zones[i] == null) continue;
                data.triggerZones.Add(new TriggerZoneSaveEntry { path = GetHierarchyPath(zones[i].transform), hasTriggered = zones[i].HasTriggered });
            }

            ServerLockdownSwitch[] switches = FindObjectsByType<ServerLockdownSwitch>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < switches.Length; i++)
            {
                if (switches[i] == null) continue;
                data.lockdownSwitches.Add(new LockdownSwitchSaveEntry { path = GetHierarchyPath(switches[i].transform), isActivated = switches[i].IsActivated });
            }

            ServerPuzzleController[] serverPuzzles = FindObjectsByType<ServerPuzzleController>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < serverPuzzles.Length; i++)
            {
                if (serverPuzzles[i] == null) continue;
                data.serverPuzzles.Add(new ServerPuzzleSaveEntry
                {
                    path = GetHierarchyPath(serverPuzzles[i].transform),
                    currentStepIndex = serverPuzzles[i].CurrentStepIndex,
                    isSequenceSolved = serverPuzzles[i].IsSequenceSolved,
                    isCardActivated = serverPuzzles[i].IsCardActivated
                });
            }

            QuestManager.Instance.CaptureCheckpointState(out Dictionary<string, QuestState> qStates, out string visId, out string visObj);
            if (qStates != null)
            {
                foreach (KeyValuePair<string, QuestState> kv in qStates)
                {
                    data.quests.Add(new QuestSaveEntry { questId = kv.Key, state = (int)kv.Value });
                }
            }
            data.visibleQuestId = visId ?? string.Empty;
            data.visibleObjectiveText = visObj ?? string.Empty;

            return data;
        }

        private void ApplySaveDataToScene(SaveGameData data)
        {
            if (GameHUDManager.HasInstance)
            {
                GameHUDManager.Instance.CloseAllOverlayPopups();
                GameHUDManager.Instance.ClosePasscodePopup();
                GameHUDManager.Instance.SetActionProgress(false, string.Empty, 0f);
                GameHUDManager.Instance.SetInteractPrompt(string.Empty);
            }

            // 1. Nguồn điện & Cửa
            DoorController.SetElectricPowerUnlocked(data.electricPowerUnlocked);
            DoorController.SetServerRoomLockdownLifted(data.serverLockdownLifted);
            DoorController.SetSubjectZeroDefeated(data.subjectZeroDefeated);
            Dictionary<string, DoorSaveEntry> doorMap = new Dictionary<string, DoorSaveEntry>(data.doors.Count);
            for (int i = 0; i < data.doors.Count; i++) doorMap[data.doors[i].path] = data.doors[i];
            DoorController[] doors = FindObjectsByType<DoorController>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < doors.Length; i++)
            {
                if (doors[i] != null && doorMap.TryGetValue(GetHierarchyPath(doors[i].transform), out DoorSaveEntry entry))
                {
                    doors[i].RestoreFromCheckpoint(entry.isOpen, entry.isUnlocked);
                }
            }

            // 2. Đồ vật & Hóa chất
            Dictionary<string, PropSaveEntry> propMap = new Dictionary<string, PropSaveEntry>(data.props.Count);
            for (int i = 0; i < data.props.Count; i++) propMap[data.props[i].path] = data.props[i];
            DraggableProp[] props = FindObjectsByType<DraggableProp>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < props.Length; i++)
            {
                if (props[i] != null && propMap.TryGetValue(GetHierarchyPath(props[i].transform), out PropSaveEntry entry))
                {
                    props[i].RestoreFromCheckpoint(entry.pos, entry.rot, entry.activeSelf);
                }
            }

            // 3. Vật phẩm nhặt / UV / Tài liệu
            Dictionary<string, bool> pickupMap = new Dictionary<string, bool>(data.pickups.Count);
            for (int i = 0; i < data.pickups.Count; i++) pickupMap[data.pickups[i].path] = data.pickups[i].activeSelf;

            PickupItem[] pickups = FindObjectsByType<PickupItem>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < pickups.Length; i++)
            {
                if (pickups[i] != null && pickupMap.TryGetValue(GetHierarchyPath(pickups[i].transform), out bool act))
                    pickups[i].gameObject.SetActive(act);
            }
            UVUpgradePickup[] uvPickups = FindObjectsByType<UVUpgradePickup>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < uvPickups.Length; i++)
            {
                if (uvPickups[i] != null && pickupMap.TryGetValue(GetHierarchyPath(uvPickups[i].transform), out bool act))
                    uvPickups[i].gameObject.SetActive(act);
            }
            DocumentItem[] docs = FindObjectsByType<DocumentItem>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < docs.Length; i++)
            {
                if (docs[i] != null && pickupMap.TryGetValue(GetHierarchyPath(docs[i].transform), out bool act))
                    docs[i].gameObject.SetActive(act);
            }

            // 4. Hộp cầu chì, Máy phát điện, Vùng kích hoạt
            Dictionary<string, bool> fbMap = new Dictionary<string, bool>(data.fuseBoxes.Count);
            for (int i = 0; i < data.fuseBoxes.Count; i++) fbMap[data.fuseBoxes[i].path] = data.fuseBoxes[i].isActivated;
            FuseBoxController[] fuseBoxes = FindObjectsByType<FuseBoxController>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < fuseBoxes.Length; i++)
            {
                if (fuseBoxes[i] != null && fbMap.TryGetValue(GetHierarchyPath(fuseBoxes[i].transform), out bool act))
                    fuseBoxes[i].RestoreFromCheckpoint(act);
            }

            Dictionary<string, GeneratorSaveEntry> genMap = new Dictionary<string, GeneratorSaveEntry>(data.generators.Count);
            for (int i = 0; i < data.generators.Count; i++) genMap[data.generators[i].path] = data.generators[i];
            GeneratorController[] generators = FindObjectsByType<GeneratorController>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < generators.Length; i++)
            {
                if (generators[i] != null && genMap.TryGetValue(GetHierarchyPath(generators[i].transform), out GeneratorSaveEntry entry))
                    generators[i].RestoreFromCheckpoint(entry.installedFuses, entry.wireRepaired, entry.circuitCompleted, entry.powerRestored);
            }

            Dictionary<string, bool> zoneMap = new Dictionary<string, bool>(data.triggerZones.Count);
            for (int i = 0; i < data.triggerZones.Count; i++) zoneMap[data.triggerZones[i].path] = data.triggerZones[i].hasTriggered;
            ObjectiveTriggerZone[] zones = FindObjectsByType<ObjectiveTriggerZone>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < zones.Length; i++)
            {
                if (zones[i] != null && zoneMap.TryGetValue(GetHierarchyPath(zones[i].transform), out bool trig))
                    zones[i].RestoreFromCheckpoint(trig);
            }

            if (data.lockdownSwitches != null && data.lockdownSwitches.Count > 0)
            {
                Dictionary<string, bool> swMap = new Dictionary<string, bool>(data.lockdownSwitches.Count);
                for (int i = 0; i < data.lockdownSwitches.Count; i++) swMap[data.lockdownSwitches[i].path] = data.lockdownSwitches[i].isActivated;
                ServerLockdownSwitch[] switches = FindObjectsByType<ServerLockdownSwitch>(FindObjectsInactive.Include, FindObjectsSortMode.None);
                for (int i = 0; i < switches.Length; i++)
                {
                    if (switches[i] != null && swMap.TryGetValue(GetHierarchyPath(switches[i].transform), out bool act))
                        switches[i].RestoreFromCheckpoint(act);
                }
            }

            if (data.serverPuzzles != null && data.serverPuzzles.Count > 0)
            {
                Dictionary<string, ServerPuzzleSaveEntry> spMap = new Dictionary<string, ServerPuzzleSaveEntry>(data.serverPuzzles.Count);
                for (int i = 0; i < data.serverPuzzles.Count; i++) spMap[data.serverPuzzles[i].path] = data.serverPuzzles[i];
                ServerPuzzleController[] serverPuzzles = FindObjectsByType<ServerPuzzleController>(FindObjectsInactive.Include, FindObjectsSortMode.None);
                for (int i = 0; i < serverPuzzles.Length; i++)
                {
                    if (serverPuzzles[i] != null && spMap.TryGetValue(GetHierarchyPath(serverPuzzles[i].transform), out ServerPuzzleSaveEntry entry))
                        serverPuzzles[i].RestoreFromCheckpoint(entry.currentStepIndex, entry.isSequenceSolved, entry.isCardActivated);
                }
            }

            // 5. Quái vật
            Dictionary<string, MonsterSaveEntry> monsterMap = new Dictionary<string, MonsterSaveEntry>(data.monsters.Count);
            for (int i = 0; i < data.monsters.Count; i++) monsterMap[data.monsters[i].path] = data.monsters[i];
            MonsterAI[] monsters = FindObjectsByType<MonsterAI>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < monsters.Length; i++)
            {
                if (monsters[i] != null && monsterMap.TryGetValue(GetHierarchyPath(monsters[i].transform), out MonsterSaveEntry entry))
                {
                    monsters[i].RestoreFromCheckpoint(entry.pos, entry.rot, entry.health, entry.isDead, entry.isDnaAbsorbed, entry.activeSelf);
                }
            }

            // 6. Nhân vật, Trang bị, Pin, DNA, Túi đồ
            FirstPersonController player = FindFirstObjectByType<FirstPersonController>();
            if (player != null)
            {
                CharacterController cc = player.GetComponent<CharacterController>();
                if (cc != null) cc.enabled = false;
                player.transform.SetPositionAndRotation(data.playerPos, data.playerRot);
                if (cc != null) cc.enabled = true;
                player.ResetForCheckpoint();

                PlayerHealth health = player.GetComponent<PlayerHealth>();
                if (health != null)
                {
                    health.SetMedicalCountsForCheckpoint(data.medkitCount, data.bandageCount);
                    health.RestoreHealthValueForLoad(data.playerHealth);
                }

                KnifeWeapon knife = player.GetComponent<KnifeWeapon>();
                if (knife != null) knife.RestoreFromCheckpoint(data.hasKnife, data.knifeDurability);

                HandgunWeapon handgun = player.GetComponent<HandgunWeapon>();
                if (handgun != null) handgun.RestoreFromCheckpoint(data.hasHandgun, data.clipAmmo, data.reserveAmmo);

                FlashlightController fl = player.GetComponent<FlashlightController>();
                if (fl != null) fl.RestoreFromCheckpoint(data.hasFlashlight, data.hasUVUpgrade);

                FlashlightBattery bat = player.GetComponent<FlashlightBattery>();
                if (bat != null) bat.RestoreFromCheckpoint(data.batteryEnergy, data.installedFirstBattery);

                DNAAbilitySystem dna = player.GetComponent<DNAAbilitySystem>();
                if (dna != null) dna.RestoreFromCheckpoint((MonsterAbilityType)data.dnaAbility, data.parasiteSB5);

                InventoryManager inv = player.GetComponent<InventoryManager>();
                if (inv != null) inv.ApplyLoadedSaveData(data.items, data.documents);
            }

            // 7. Nhiệm vụ
            Dictionary<string, QuestState> qDict = new Dictionary<string, QuestState>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < data.quests.Count; i++)
            {
                qDict[data.quests[i].questId] = (QuestState)data.quests[i].state;
            }
            QuestManager.Instance.RestoreCheckpointState(qDict, data.visibleQuestId, data.visibleObjectiveText);

            GameEvents.RaisePlayerRespawned();
        }

        public static string FormatPlayTime(float totalSeconds)
        {
            int sec = Mathf.Max(0, Mathf.FloorToInt(totalSeconds));
            int hours = sec / 3600;
            int mins = (sec % 3600) / 60;
            int remSec = sec % 60;
            return hours > 0 ? $"{hours:00}:{mins:00}:{remSec:00}" : $"{mins:00}:{remSec:00}";
        }

        private static string GetHierarchyPath(Transform target)
        {
            if (target == null) return string.Empty;
            string path = target.name;
            Transform cur = target.parent;
            while (cur != null)
            {
                path = cur.name + "/" + path;
                cur = cur.parent;
            }
            return path;
        }
    }
}
