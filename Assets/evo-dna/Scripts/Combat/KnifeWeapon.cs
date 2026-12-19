using UnityEngine;
using UnityEngine.InputSystem;
using EvoDNA.AI;
using EvoDNA.Audio;
using EvoDNA.Interaction;
using EvoDNA.Player;
using EvoDNA.Systems;
using EvoDNA.UI;

namespace EvoDNA.Combat
{
    public class KnifeWeapon : MonoBehaviour
    {
        [Header("Unlock State (Phải nhặt trong phòng mới dùng được)")]
        [SerializeField] private bool hasKnife = false;

        [Header("Knife Rules (GDD Table 6.5: 34 dmg, 1.5m, 0.6s, 3 hits break, Scroll/Hotbar to equip)")]
        [SerializeField] private int maxDurability = 3;
        [SerializeField] private int currentDurability = 3;
        [SerializeField] private float stabDamage = 34f;
        [SerializeField] private float stabRange = 1.65f;
        [SerializeField] private float stabCooldown = 0.6f;

        [Header("First-Person Viewmodel")]
        [SerializeField] private Transform cameraTransform;
        [SerializeField] private GameObject knifePrefab;
        [SerializeField] private Vector3 hipLocalPos = new Vector3(0.24f, -0.19f, 0.42f);
        [SerializeField] private Vector3 hipLocalEuler = new Vector3(12f, 88f, -12f);
        [SerializeField] private Vector3 hipLocalScale = new Vector3(2.4f, 2.4f, 2.4f);

        private InteractionRaycast interactionRaycast;
        private FirstPersonController fpController;
        private PlayerHealth playerHealth;
        private DNAAbilitySystem dnaSystem;
        private HandgunWeapon handgunWeapon;
        private InventoryManager inventoryManager;
        private GameObject knifeInstance;

        private bool isKnifeEquipped;
        private float lastStabTime;
        private float stabAnimThrust;

        public bool HasKnife => hasKnife;
        public bool IsKnifeEquipped => hasKnife && isKnifeEquipped && currentDurability > 0;
        public int CurrentDurability => currentDurability;
        public int MaxDurability => maxDurability;

        private void Awake()
        {
            interactionRaycast = GetComponent<InteractionRaycast>();
            fpController = GetComponent<FirstPersonController>();
            playerHealth = GetComponent<PlayerHealth>();
            dnaSystem = GetComponent<DNAAbilitySystem>();
            inventoryManager = GetComponent<InventoryManager>();

            if (cameraTransform == null && Camera.main != null)
            {
                cameraTransform = Camera.main.transform;
            }

            handgunWeapon = GetComponent<HandgunWeapon>();
            if (handgunWeapon == null)
            {
                handgunWeapon = gameObject.AddComponent<HandgunWeapon>();
            }

            EnsureKnifeViewmodel();
            SetEquipped(false);
        }

        private void EnsureKnifeViewmodel()
        {
            if (cameraTransform == null) return;

            Transform existing = cameraTransform.Find("FPS_Knife");
            if (existing != null)
            {
                knifeInstance = existing.gameObject;
                return;
            }

            if (knifePrefab == null)
            {
                WeaponLibrary library = WeaponLibrary.Load();
                if (library != null) knifePrefab = library.knifePrefab;
            }

#if UNITY_EDITOR
            if (knifePrefab == null)
            {
                knifePrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(
                    "Assets/evo-dna/wepon/Knife/Model/Knife.prefab");
            }
#endif

            if (knifePrefab != null)
            {
                knifeInstance = Instantiate(knifePrefab, cameraTransform);
                knifeInstance.name = "FPS_Knife";
                knifeInstance.transform.localPosition = hipLocalPos;
                knifeInstance.transform.localEulerAngles = hipLocalEuler;
                knifeInstance.transform.localScale = hipLocalScale;

                Collider[] cols = knifeInstance.GetComponentsInChildren<Collider>();
                for (int i = 0; i < cols.Length; i++)
                {
                    if (cols[i] != null) cols[i].enabled = false;
                }
            }
        }

        public void RestoreFromCheckpoint(bool savedHasKnife, int savedDurability)
        {
            hasKnife = savedHasKnife;
            currentDurability = Mathf.Clamp(savedDurability, 0, maxDurability);
            stabAnimThrust = 0f;
            SetEquipped(false);
        }

        public void ToggleEquip()
        {
            if (!hasKnife)
            {
                GameHUDManager.Instance.ShowNotification("Bạn chưa có Dao! Hãy tìm và nhặt Dao trong phòng.", 2.0f);
                return;
            }

            if (currentDurability <= 0)
            {
                GameHUDManager.Instance.ShowNotification("Dao đã gãy sau 3 lần đâm! Hãy tìm con dao khác.", 2.2f);
                return;
            }

            SetEquipped(!isKnifeEquipped);
        }

        public void SetEquipped(bool equippedState)
        {
            isKnifeEquipped = hasKnife && equippedState && currentDurability > 0;

            if (knifeInstance != null)
            {
                knifeInstance.SetActive(isKnifeEquipped);
            }

            if (isKnifeEquipped && handgunWeapon != null && handgunWeapon.IsEquipped)
            {
                handgunWeapon.SetEquipped(false);
            }

            RefreshWeaponHUD();
        }

        private void Update()
        {
            if (GameFlowManager.IsGameplayBlocked) return;

            Mouse mouse = Mouse.current;
            if (mouse == null) return;

            bool blockedState = DoorController.IsPasscodePopupOpen ||
                                GameHUDManager.IsAnyOverlayPopupOpen ||
                                (playerHealth != null && (playerHealth.IsDead || playerHealth.IsHealing)) ||
                                (fpController != null && (fpController.IsHidden || fpController.IsDraggingHeavyProp)) ||
                                (interactionRaycast != null && (interactionRaycast.IsCarryingProp || interactionRaycast.IsPlayerHiding || interactionRaycast.IsAbsorbingDNA));

            if (blockedState)
            {
                if (isKnifeEquipped && fpController != null && (fpController.IsHidden || fpController.IsDraggingHeavyProp))
                {
                    SetEquipped(false);
                }
                return;
            }

            // Con lăn chuột: Chuyển đổi mượt giữa Dao <-> Súng lục (GDD Bảng 3.1)
            float scrollY = mouse.scroll.ReadValue().y;
            if (Mathf.Abs(scrollY) > 0.1f)
            {
                HandleMouseWheelWeaponSwitch();
                return;
            }

            if (!IsKnifeEquipped) return;

            // GDD: Không thể tấn công khi đang chạy nhanh (Shift)
            bool isSprinting = fpController != null && fpController.IsSprinting;

            // Chuột trái: Đâm dao (nhường nếu đang ngắm xác quái để giữ hấp thụ DNA)
            bool lookingAtDeadMonster = interactionRaycast != null && interactionRaycast.IsAimingAtAbsorbableMonster;
            if (!isSprinting && !lookingAtDeadMonster && mouse.leftButton.wasPressedThisFrame && Time.time - lastStabTime >= stabCooldown)
            {
                PerformStab();
            }

            UpdateKnifeViewmodel();
        }

        private void HandleMouseWheelWeaponSwitch()
        {
            bool canKnife = hasKnife && currentDurability > 0;
            bool canGun = handgunWeapon != null && handgunWeapon.HasHandgun;
            if (!canKnife && !canGun) return;

            if (IsKnifeEquipped)
            {
                if (canGun) handgunWeapon.SetEquipped(true);
                else SetEquipped(false);
            }
            else if (handgunWeapon != null && handgunWeapon.IsEquipped)
            {
                if (canKnife) SetEquipped(true);
                else handgunWeapon.SetEquipped(false);
            }
            else
            {
                if (canKnife) SetEquipped(true);
                else if (canGun) handgunWeapon.SetEquipped(true);
            }
        }

        private void PerformStab()
        {
            lastStabTime = Time.time;
            stabAnimThrust = 1f;

            // Hủy tàng hình ngay lập tức khi tấn công (GDD Bảng 6.4)
            if (dnaSystem != null) dnaSystem.CancelCloakOnAction();
            AudioManager.Instance.PlayKnifeSwing();

            if (cameraTransform == null) return;

            float scale = Mathf.Max(0.5f, transform.localScale.y);
            Ray ray = new Ray(cameraTransform.position, cameraTransform.forward);

            if (Physics.SphereCast(ray, 0.30f * scale, out RaycastHit hit, stabRange * scale, ~0, QueryTriggerInteraction.Ignore))
            {
                FuseBoxController fuseBox = hit.collider.GetComponentInParent<FuseBoxController>();
                if (fuseBox != null)
                {
                    fuseBox.TriggerBreakByWeapon("Dao Sinh Tồn");
                    return;
                }

                // Sprint 4: Đâm trúng Trùm Subject Zero (Trùm tự tính giáp / lõi / đạn xuyên giáp và hiện thông báo)
                SubjectZeroAI boss = hit.collider.GetComponentInParent<SubjectZeroAI>();
                if (boss != null && !boss.IsDead)
                {
                    bool armorPiercing = dnaSystem != null && dnaSystem.IsArmorPiercingActive;
                    boss.ReceiveHit(stabDamage, hit.collider, hit.point, transform.position, armorPiercing);
                    AudioManager.Instance.PlayKnifeHitFlesh(hit.point);
                    currentDurability--;
                    RefreshWeaponHUD();
                    if (currentDurability <= 0)
                    {
                        HandleKnifeBroken();
                    }
                    return;
                }

                MonsterAI monster = hit.collider.GetComponentInParent<MonsterAI>();
                if (monster != null && !monster.IsDead)
                {
                    // GDD: Tấn công từ phía sau khi quái chưa phát hiện gây gấp đôi sát thương
                    bool isBackstab = monster.IsUnawareOfPlayer && Vector3.Dot(monster.transform.forward, transform.forward) > 0.25f;
                    float finalDamage = isBackstab ? stabDamage * 2f : stabDamage;

                    monster.TakeDamage(finalDamage);
                    AudioManager.Instance.PlayKnifeHitFlesh(hit.point);
                    currentDurability--;
                    RefreshWeaponHUD();

                    string tag = isBackstab ? "ĐÁNH LÉN x2! " : string.Empty;
                    GameHUDManager.Instance.ShowNotification($"{tag}Đâm trúng quái (-{Mathf.RoundToInt(finalDamage)} HP | Độ bền: {currentDurability}/{maxDurability})", 2.0f);

                    if (currentDurability <= 0)
                    {
                        HandleKnifeBroken();
                    }
                }
            }
        }

        private void HandleKnifeBroken()
        {
            AudioManager.Instance.PlayKnifeBreak();

            // Xóa ngay con dao đã gãy khỏi hành trang 9 ô để trả lại slot trống
            if (inventoryManager == null) inventoryManager = GetComponent<InventoryManager>();
            if (inventoryManager != null)
            {
                inventoryManager.ConsumeFirstOfCategory(ItemCategory.Knife);
            }

            if (inventoryManager != null && inventoryManager.HasCategory(ItemCategory.Knife))
            {
                // Nếu còn dao dự phòng trong túi thì tự đổi sang con mới
                currentDurability = maxDurability;
                RefreshWeaponHUD();
                GameHUDManager.Instance.ShowNotification($"Dao đã gãy! Đã chuyển sang dao dự phòng ({currentDurability}/{maxDurability}).", 2.4f);
            }
            else
            {
                hasKnife = false;
                currentDurability = 0;
                SetEquipped(false);
                GameHUDManager.Instance.ShowNotification("Dao đã gãy sau 3 lần đâm và bị hủy khỏi túi đồ! Hãy tìm dao khác.", 2.6f);
            }
        }

        private void RefreshWeaponHUD()
        {
            if (!IsKnifeEquipped)
            {
                if (handgunWeapon == null || !handgunWeapon.IsEquipped)
                {
                    GameHUDManager.Instance.SetWeaponHUD(false, string.Empty);
                }
                return;
            }

            string bars = new string('|', currentDurability) + new string('.', Mathf.Max(0, maxDurability - currentDurability));
            GameHUDManager.Instance.SetWeaponHUD(true, $"DAO SINH TỒN [{bars}] {currentDurability}/{maxDurability}  ([Chuột Trái] Đâm | [Cuộn chuột] Đổi)");
        }

        private void UpdateKnifeViewmodel()
        {
            if (knifeInstance == null) return;

            stabAnimThrust = Mathf.MoveTowards(stabAnimThrust, 0f, Time.deltaTime * 5.5f);
            float thrustCurve = Mathf.Sin(stabAnimThrust * Mathf.PI);

            Vector3 targetPos = hipLocalPos + new Vector3(-0.06f * thrustCurve, 0.03f * thrustCurve, 0.24f * thrustCurve);
            Vector3 targetEuler = hipLocalEuler + new Vector3(-18f * thrustCurve, -10f * thrustCurve, 0f);

            knifeInstance.transform.localPosition = Vector3.Lerp(knifeInstance.transform.localPosition, targetPos, Time.deltaTime * 22f);
            knifeInstance.transform.localRotation = Quaternion.Slerp(knifeInstance.transform.localRotation, Quaternion.Euler(targetEuler), Time.deltaTime * 22f);
        }

        public void PickupNewKnife()
        {
            hasKnife = true;
            currentDurability = maxDurability;
            SetEquipped(true);
            GameHUDManager.Instance.ShowNotification($"Đã nhặt Dao Sinh Tồn! [Cuộn chuột / Phím 1-9] Rút Dao (Độ bền {currentDurability}/{maxDurability})", 2.6f);
        }
    }
}
