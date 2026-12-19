using System.Collections.Generic;
using UnityEngine;
using EvoDNA.AI;
using EvoDNA.Audio;
using EvoDNA.Combat;
using EvoDNA.Interaction;
using EvoDNA.Player;
using EvoDNA.UI;

namespace EvoDNA.Systems
{
    /// <summary>
    /// Quản lý chụp ảnh toàn bộ trạng thái thế giới (Full World Snapshot) tại từng mốc Checkpoint
    /// và tua ngược hoàn toàn khi người chơi chết -> bấm "TẢI LẠI CHECKPOINT":
    /// - Toàn bộ Cửa (đóng/mở, khóa, nguồn điện cầu chì)
    /// - Toàn bộ Quái vật (vị trí tuần tra, máu, sống/chết, trạng thái hấp thụ DNA)
    /// - Toàn bộ Vật phẩm nhặt, Đồ vật kéo/ném, Bình hóa chất vỡ, Tài liệu, Hộp cầu chì
    /// - Toàn bộ Trang bị người chơi (Dao, Súng & đạn, Đèn pin & UV, Pin, Băng gạc/Medkit, DNA, Túi đồ, Nhiệm vụ)
    /// </summary>
    public class CheckpointSnapshotManager : MonoBehaviour
    {
        private static CheckpointSnapshotManager instance;

        public static bool HasInstance => instance != null;

        public static CheckpointSnapshotManager Instance
        {
            get
            {
                if (instance == null)
                {
                    instance = FindFirstObjectByType<CheckpointSnapshotManager>();
                    if (instance == null)
                    {
                        GameObject go = new GameObject("EvoDNA_CheckpointManager");
                        instance = go.AddComponent<CheckpointSnapshotManager>();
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

        private struct DoorStateSnapshot
        {
            public DoorController door;
            public bool isOpen;
            public bool isUnlocked;
        }

        private struct MonsterStateSnapshot
        {
            public MonsterAI monster;
            public Vector3 position;
            public Quaternion rotation;
            public float health;
            public bool isDead;
            public bool isDnaAbsorbed;
            public bool activeSelf;
        }

        private struct PropStateSnapshot
        {
            public DraggableProp prop;
            public Vector3 position;
            public Quaternion rotation;
            public bool activeSelf;
        }

        private struct ActiveStateSnapshot
        {
            public GameObject target;
            public bool activeSelf;
        }

        private struct FuseBoxSnapshot
        {
            public FuseBoxController fuseBox;
            public bool isActivated;
        }

        private struct TriggerZoneSnapshot
        {
            public ObjectiveTriggerZone zone;
            public bool hasTriggered;
        }

        private struct GeneratorSnapshot
        {
            public GeneratorController generator;
            public int installedFuses;
            public bool wireRepaired;
            public bool circuitCompleted;
            public bool powerRestored;
        }

        private struct LockdownSwitchSnapshot
        {
            public ServerLockdownSwitch lockdownSwitch;
            public bool isActivated;
        }

        private struct ServerPuzzleSnapshot
        {
            public ServerPuzzleController serverPuzzle;
            public int currentStepIndex;
            public bool isSequenceSolved;
            public bool isCardActivated;
        }

        private bool hasSnapshot;
        private string currentCheckpointLabel = "CP0 - Phòng Khởi Đầu";

        // Player & Gear snapshot
        private Vector3 savedPlayerPos;
        private Quaternion savedPlayerRot = Quaternion.identity;
        private int savedMedkitCount;
        private int savedBandageCount;
        private bool savedHasKnife;
        private int savedKnifeDurability;
        private bool savedHasHandgun;
        private int savedClipAmmo;
        private int savedReserveAmmo;
        private bool savedHasFlashlight;
        private bool savedHasUV;
        private float savedBatteryEnergy;
        private bool savedInstalledFirstBattery;
        private MonsterAbilityType savedDnaAbility;
        private bool savedParasiteSB5;

        // World snapshot
        private bool savedElectricPowerUnlocked;
        private bool savedServerLockdownLifted;
        private bool savedSubjectZeroDefeated;
        private readonly List<DoorStateSnapshot> doorSnapshots = new List<DoorStateSnapshot>(64);
        private readonly List<MonsterStateSnapshot> monsterSnapshots = new List<MonsterStateSnapshot>(16);
        private readonly List<PropStateSnapshot> propSnapshots = new List<PropStateSnapshot>(64);
        private readonly List<ActiveStateSnapshot> pickupActiveSnapshots = new List<ActiveStateSnapshot>(64);
        private readonly List<FuseBoxSnapshot> fuseBoxSnapshots = new List<FuseBoxSnapshot>(8);
        private readonly List<TriggerZoneSnapshot> triggerZoneSnapshots = new List<TriggerZoneSnapshot>(16);
        private readonly List<GeneratorSnapshot> generatorSnapshots = new List<GeneratorSnapshot>(4);
        private readonly List<LockdownSwitchSnapshot> lockdownSwitchSnapshots = new List<LockdownSwitchSnapshot>(4);
        private readonly List<ServerPuzzleSnapshot> serverPuzzleSnapshots = new List<ServerPuzzleSnapshot>(4);

        // Quest snapshot
        private Dictionary<string, QuestState> savedQuestStates;
        private string savedVisibleQuestId = string.Empty;
        private string savedVisibleObjectiveText = string.Empty;

        public bool HasSnapshot => hasSnapshot;
        public string CurrentCheckpointLabel => currentCheckpointLabel;

        private void Awake()
        {
            if (instance != null && instance != this)
            {
                Destroy(gameObject);
                return;
            }
            instance = this;
        }

        /// <summary>
        /// Chụp ảnh toàn bộ trạng thái hiện tại của người chơi và cả thế giới làm điểm Checkpoint.
        /// </summary>
        public void CaptureCheckpoint(string checkpointLabel, Vector3 playerPos, Quaternion playerRot, bool showNotification = false)
        {
            currentCheckpointLabel = string.IsNullOrEmpty(checkpointLabel) ? "Checkpoint" : checkpointLabel;
            savedPlayerPos = playerPos;
            savedPlayerRot = playerRot;

            FirstPersonController player = FindFirstObjectByType<FirstPersonController>();
            if (player != null)
            {
                PlayerHealth health = player.GetComponent<PlayerHealth>();
                if (health != null)
                {
                    savedMedkitCount = health.MedkitCount;
                    savedBandageCount = health.BandageCount;
                }

                KnifeWeapon knife = player.GetComponent<KnifeWeapon>();
                if (knife != null)
                {
                    savedHasKnife = knife.HasKnife;
                    savedKnifeDurability = knife.CurrentDurability;
                }

                HandgunWeapon handgun = player.GetComponent<HandgunWeapon>();
                if (handgun != null)
                {
                    savedHasHandgun = handgun.HasHandgun;
                    savedClipAmmo = handgun.CurrentClipAmmo;
                    savedReserveAmmo = handgun.ReserveAmmo;
                }

                FlashlightController fl = player.GetComponent<FlashlightController>();
                if (fl != null)
                {
                    savedHasFlashlight = fl.HasFlashlight;
                    savedHasUV = fl.HasUVUpgrade;
                }

                FlashlightBattery bat = player.GetComponent<FlashlightBattery>();
                if (bat != null)
                {
                    savedBatteryEnergy = bat.CurrentEnergy;
                    savedInstalledFirstBattery = bat.HasInstalledFirstBattery;
                }

                DNAAbilitySystem dna = player.GetComponent<DNAAbilitySystem>();
                if (dna != null)
                {
                    savedDnaAbility = dna.CurrentAbility;
                    savedParasiteSB5 = dna.HasTriggeredFirstParasiteSB5;
                }

                InventoryManager inv = player.GetComponent<InventoryManager>();
                if (inv != null)
                {
                    inv.SaveInventoryAtCheckpoint();
                }
            }

            // 1. Nguồn điện & toàn bộ Cửa
            savedElectricPowerUnlocked = DoorController.IsElectricPowerUnlocked;
            savedServerLockdownLifted = DoorController.IsServerRoomLockdownLifted;
            savedSubjectZeroDefeated = DoorController.IsSubjectZeroDefeated;
            doorSnapshots.Clear();
            DoorController[] allDoors = FindObjectsByType<DoorController>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < allDoors.Length; i++)
            {
                if (allDoors[i] == null) continue;
                doorSnapshots.Add(new DoorStateSnapshot
                {
                    door = allDoors[i],
                    isOpen = allDoors[i].IsOpen,
                    isUnlocked = allDoors[i].IsUnlocked
                });
            }

            // 2. Toàn bộ Quái vật
            monsterSnapshots.Clear();
            MonsterAI[] allMonsters = FindObjectsByType<MonsterAI>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < allMonsters.Length; i++)
            {
                if (allMonsters[i] == null) continue;
                monsterSnapshots.Add(new MonsterStateSnapshot
                {
                    monster = allMonsters[i],
                    position = allMonsters[i].transform.position,
                    rotation = allMonsters[i].transform.rotation,
                    health = allMonsters[i].CurrentHealth,
                    isDead = allMonsters[i].IsDead,
                    isDnaAbsorbed = allMonsters[i].IsDnaAbsorbed,
                    activeSelf = allMonsters[i].gameObject.activeSelf
                });
            }

            // 3. Toàn bộ Đồ vật di chuyển / kéo / ném / hóa chất
            propSnapshots.Clear();
            DraggableProp[] allProps = FindObjectsByType<DraggableProp>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < allProps.Length; i++)
            {
                if (allProps[i] == null) continue;
                propSnapshots.Add(new PropStateSnapshot
                {
                    prop = allProps[i],
                    position = allProps[i].transform.position,
                    rotation = allProps[i].transform.rotation,
                    activeSelf = allProps[i].gameObject.activeSelf
                });
            }

            // 4. Toàn bộ Vật phẩm nhặt (PickupItem, UVUpgradePickup, DocumentItem)
            pickupActiveSnapshots.Clear();
            PickupItem[] allPickups = FindObjectsByType<PickupItem>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < allPickups.Length; i++)
            {
                if (allPickups[i] == null) continue;
                pickupActiveSnapshots.Add(new ActiveStateSnapshot
                {
                    target = allPickups[i].gameObject,
                    activeSelf = allPickups[i].gameObject.activeSelf
                });
            }

            UVUpgradePickup[] allUvPickups = FindObjectsByType<UVUpgradePickup>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < allUvPickups.Length; i++)
            {
                if (allUvPickups[i] == null) continue;
                pickupActiveSnapshots.Add(new ActiveStateSnapshot
                {
                    target = allUvPickups[i].gameObject,
                    activeSelf = allUvPickups[i].gameObject.activeSelf
                });
            }

            DocumentItem[] allDocs = FindObjectsByType<DocumentItem>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < allDocs.Length; i++)
            {
                if (allDocs[i] == null) continue;
                pickupActiveSnapshots.Add(new ActiveStateSnapshot
                {
                    target = allDocs[i].gameObject,
                    activeSelf = allDocs[i].gameObject.activeSelf
                });
            }

            // 5. Hộp cầu chì & vùng kích hoạt nhiệm vụ
            fuseBoxSnapshots.Clear();
            FuseBoxController[] allFuseBoxes = FindObjectsByType<FuseBoxController>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < allFuseBoxes.Length; i++)
            {
                if (allFuseBoxes[i] == null) continue;
                fuseBoxSnapshots.Add(new FuseBoxSnapshot
                {
                    fuseBox = allFuseBoxes[i],
                    isActivated = allFuseBoxes[i].IsActivated
                });
            }

            triggerZoneSnapshots.Clear();
            ObjectiveTriggerZone[] allZones = FindObjectsByType<ObjectiveTriggerZone>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < allZones.Length; i++)
            {
                if (allZones[i] == null) continue;
                triggerZoneSnapshots.Add(new TriggerZoneSnapshot
                {
                    zone = allZones[i],
                    hasTriggered = allZones[i].HasTriggered
                });
            }

            generatorSnapshots.Clear();
            GeneratorController[] allGenerators = FindObjectsByType<GeneratorController>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < allGenerators.Length; i++)
            {
                if (allGenerators[i] == null) continue;
                generatorSnapshots.Add(new GeneratorSnapshot
                {
                    generator = allGenerators[i],
                    installedFuses = allGenerators[i].InstalledFuses,
                    wireRepaired = allGenerators[i].WireRepaired,
                    circuitCompleted = allGenerators[i].CircuitCompleted,
                    powerRestored = allGenerators[i].PowerRestored
                });
            }

            lockdownSwitchSnapshots.Clear();
            ServerLockdownSwitch[] allLockdownSwitches = FindObjectsByType<ServerLockdownSwitch>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < allLockdownSwitches.Length; i++)
            {
                if (allLockdownSwitches[i] == null) continue;
                lockdownSwitchSnapshots.Add(new LockdownSwitchSnapshot
                {
                    lockdownSwitch = allLockdownSwitches[i],
                    isActivated = allLockdownSwitches[i].IsActivated
                });
            }

            serverPuzzleSnapshots.Clear();
            ServerPuzzleController[] allServerPuzzles = FindObjectsByType<ServerPuzzleController>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < allServerPuzzles.Length; i++)
            {
                if (allServerPuzzles[i] == null) continue;
                serverPuzzleSnapshots.Add(new ServerPuzzleSnapshot
                {
                    serverPuzzle = allServerPuzzles[i],
                    currentStepIndex = allServerPuzzles[i].CurrentStepIndex,
                    isSequenceSolved = allServerPuzzles[i].IsSequenceSolved,
                    isCardActivated = allServerPuzzles[i].IsCardActivated
                });
            }

            // 6. Tiến độ nhiệm vụ
            QuestManager.Instance.CaptureCheckpointState(out savedQuestStates, out savedVisibleQuestId, out savedVisibleObjectiveText);

            hasSnapshot = true;

            // Tự động ghi ra khe lưu JSON hiện hành nếu đây là mốc tiến trình thực sự (CP1, CP2, CP3, CP4, Safe Room...)
            if (!currentCheckpointLabel.StartsWith("CP0", System.StringComparison.OrdinalIgnoreCase))
            {
                SaveManager.Instance.AutoSaveActiveSlot(currentCheckpointLabel);
            }

            if (showNotification)
            {
                if (AudioManager.HasInstance) AudioManager.Instance.PlayUiSaveGame();
                if (GameHUDManager.HasInstance)
                {
                    GameHUDManager.Instance.ShowNotification($"Đã lưu Checkpoint: {currentCheckpointLabel}", 2.6f);
                }
            }
        }

        /// <summary>
        /// Tua ngược toàn bộ thế giới & người chơi về đúng trạng thái tại Checkpoint gần nhất.
        /// </summary>
        public bool RestoreLastCheckpoint(PlayerHealth playerHealth)
        {
            if (!hasSnapshot) return false;

            // Đóng toàn bộ popup UI nếu có
            if (GameHUDManager.HasInstance)
            {
                GameHUDManager.Instance.CloseAllOverlayPopups();
                GameHUDManager.Instance.ClosePasscodePopup();
                GameHUDManager.Instance.SetActionProgress(false, string.Empty, 0f);
                GameHUDManager.Instance.SetInteractPrompt(string.Empty);
            }

            // 1. Khôi phục nguồn điện & toàn bộ Cửa về đúng trạng thái đóng/mở/khóa lúc lưu Checkpoint
            DoorController.SetElectricPowerUnlocked(savedElectricPowerUnlocked);
            DoorController.SetServerRoomLockdownLifted(savedServerLockdownLifted);
            DoorController.SetSubjectZeroDefeated(savedSubjectZeroDefeated);
            for (int i = 0; i < doorSnapshots.Count; i++)
            {
                DoorStateSnapshot snap = doorSnapshots[i];
                if (snap.door != null)
                {
                    snap.door.RestoreFromCheckpoint(snap.isOpen, snap.isUnlocked);
                }
            }

            // 2. Khôi phục toàn bộ Đồ vật kéo/ném/hóa chất (về đúng vị trí & nguyên vẹn)
            for (int i = 0; i < propSnapshots.Count; i++)
            {
                PropStateSnapshot snap = propSnapshots[i];
                if (snap.prop != null)
                {
                    snap.prop.RestoreFromCheckpoint(snap.position, snap.rotation, snap.activeSelf);
                }
            }

            // 3. Khôi phục toàn bộ Vật phẩm nhặt / UV / Tài liệu
            for (int i = 0; i < pickupActiveSnapshots.Count; i++)
            {
                ActiveStateSnapshot snap = pickupActiveSnapshots[i];
                if (snap.target != null)
                {
                    snap.target.SetActive(snap.activeSelf);
                }
            }

            // 4. Khôi phục Hộp cầu chì & vùng nhiệm vụ
            for (int i = 0; i < fuseBoxSnapshots.Count; i++)
            {
                FuseBoxSnapshot snap = fuseBoxSnapshots[i];
                if (snap.fuseBox != null)
                {
                    snap.fuseBox.RestoreFromCheckpoint(snap.isActivated);
                }
            }

            for (int i = 0; i < triggerZoneSnapshots.Count; i++)
            {
                TriggerZoneSnapshot snap = triggerZoneSnapshots[i];
                if (snap.zone != null)
                {
                    snap.zone.RestoreFromCheckpoint(snap.hasTriggered);
                }
            }

            for (int i = 0; i < generatorSnapshots.Count; i++)
            {
                GeneratorSnapshot snap = generatorSnapshots[i];
                if (snap.generator != null)
                {
                    snap.generator.RestoreFromCheckpoint(snap.installedFuses, snap.wireRepaired, snap.circuitCompleted, snap.powerRestored);
                }
            }

            for (int i = 0; i < lockdownSwitchSnapshots.Count; i++)
            {
                LockdownSwitchSnapshot snap = lockdownSwitchSnapshots[i];
                if (snap.lockdownSwitch != null)
                {
                    snap.lockdownSwitch.RestoreFromCheckpoint(snap.isActivated);
                }
            }

            for (int i = 0; i < serverPuzzleSnapshots.Count; i++)
            {
                ServerPuzzleSnapshot snap = serverPuzzleSnapshots[i];
                if (snap.serverPuzzle != null)
                {
                    snap.serverPuzzle.RestoreFromCheckpoint(snap.currentStepIndex, snap.isSequenceSolved, snap.isCardActivated);
                }
            }

            // 5. Khôi phục toàn bộ Quái vật (đưa về đúng vị trí tuần tra & trạng thái sống/chết lúc lưu Checkpoint)
            for (int i = 0; i < monsterSnapshots.Count; i++)
            {
                MonsterStateSnapshot snap = monsterSnapshots[i];
                if (snap.monster != null)
                {
                    snap.monster.RestoreFromCheckpoint(
                        snap.position,
                        snap.rotation,
                        snap.health,
                        snap.isDead,
                        snap.isDnaAbsorbed,
                        snap.activeSelf);
                }
            }

            // 6. Khôi phục Nhân vật & toàn bộ trang bị, đạn, pin, DNA, túi đồ
            GameObject playerObj = playerHealth != null ? playerHealth.gameObject : null;
            if (playerObj != null)
            {
                CharacterController cc = playerObj.GetComponent<CharacterController>();
                if (cc != null) cc.enabled = false;
                playerObj.transform.SetPositionAndRotation(savedPlayerPos, savedPlayerRot);
                if (cc != null) cc.enabled = true;

                FirstPersonController fp = playerObj.GetComponent<FirstPersonController>();
                if (fp != null) fp.ResetForCheckpoint();

                playerHealth.SetMedicalCountsForCheckpoint(savedMedkitCount, savedBandageCount);

                KnifeWeapon knife = playerObj.GetComponent<KnifeWeapon>();
                if (knife != null) knife.RestoreFromCheckpoint(savedHasKnife, savedKnifeDurability);

                HandgunWeapon handgun = playerObj.GetComponent<HandgunWeapon>();
                if (handgun != null) handgun.RestoreFromCheckpoint(savedHasHandgun, savedClipAmmo, savedReserveAmmo);

                FlashlightController fl = playerObj.GetComponent<FlashlightController>();
                if (fl != null) fl.RestoreFromCheckpoint(savedHasFlashlight, savedHasUV);

                FlashlightBattery bat = playerObj.GetComponent<FlashlightBattery>();
                if (bat != null) bat.RestoreFromCheckpoint(savedBatteryEnergy, savedInstalledFirstBattery);

                DNAAbilitySystem dna = playerObj.GetComponent<DNAAbilitySystem>();
                if (dna != null) dna.RestoreFromCheckpoint(savedDnaAbility, savedParasiteSB5);

                InventoryManager inv = playerObj.GetComponent<InventoryManager>();
                if (inv != null) inv.RestoreInventoryOnDeath();

                // Cửa nhận lại đúng vị trí mới của người chơi (sau khi túi đồ đã khôi phục để lời nhắc [E] hiện đúng)
                DoorController.ResyncPlayerPresence(fp);
            }

            // 7. Khôi phục trạng thái Nhiệm vụ
            QuestManager.Instance.RestoreCheckpointState(savedQuestStates, savedVisibleQuestId, savedVisibleObjectiveText);

            return true;
        }
    }
}
