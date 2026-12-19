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
    public class HandgunWeapon : MonoBehaviour
    {
        public const int MaxReserveAmmo = InventoryManager.MaxAmmoCount;
        private const int MinimumClipCapacity = 10;

        [Header("Unlock State (Phải nhặt mới dùng được)")]
        [SerializeField] private bool hasHandgun = false;

        [Header("Handgun Rules (F Equip, R Reload 2s, LMB Shoot, RMB Aim, 10-round clip)")]
        [SerializeField] private int clipCapacity = 10;
        [SerializeField] private int pickupClipAmmo = 10;
        [SerializeField] private float bulletDamage = 25f;
        [SerializeField] private float fireRange = 30f;
        [SerializeField] private float fireCooldown = 0.8f;
        [SerializeField] private float reloadDuration = 2.0f;
        [SerializeField] private float gunfireNoiseRadius = 30f;

        [Header("First-Person Viewmodel & ADS")]
        [SerializeField] private Transform cameraTransform;
        [SerializeField] private GameObject handgunPrefab;
        [SerializeField] private Vector3 hipLocalPos = new Vector3(0.24f, -0.22f, 0.46f);
        [SerializeField] private Vector3 aimLocalPos = new Vector3(0.06f, -0.15f, 0.36f);
        [SerializeField] private Vector3 hipLocalEuler = new Vector3(0f, 0f, 0f);
        [SerializeField] private Vector3 hipLocalScale = new Vector3(1.1f, 1.1f, 1.1f);
        [SerializeField] private float normalFov = 60f;
        [SerializeField] private float aimFov = 46f;

        private InteractionRaycast interactionRaycast;
        private FirstPersonController fpController;
        private PlayerHealth playerHealth;
        private DNAAbilitySystem dnaSystem;
        private KnifeWeapon knifeWeapon;
        private InventoryManager inventoryManager;
        private Camera mainCamera;
        private GameObject handgunInstance;
        private SimpleShoot simpleShoot;

        // Chưa có súng thì băng luôn rỗng; pickupClipAmmo chỉ được nạp khi nhặt súng lần đầu
        [System.NonSerialized] private int currentClipAmmo;
        private bool isEquipped;
        private bool isReloading;
        private bool isApplyingReload;
        private bool isAiming;
        private float lastFireTime;
        private float reloadTimer;
        private float recoilOffset;

        public bool HasHandgun => hasHandgun;
        public bool IsEquipped => hasHandgun && isEquipped;
        public int ClipCapacity => clipCapacity;
        public int CurrentClipAmmo => currentClipAmmo;
        // Đạn dự trữ chỉ lưu trong túi đồ, súng không giữ bản sao riêng
        public int ReserveAmmo => inventoryManager != null
            ? Mathf.Min(MaxReserveAmmo, inventoryManager.GetCategoryCount(ItemCategory.Ammo))
            : 0;

        private void Awake()
        {
            // Chặn component HandgunWeapon bị gắn nhầm lên vật phẩm nhặt trên bản đồ (PickupItem)
            if (GetComponent<PickupItem>() != null || GetComponent<CharacterController>() == null)
            {
                enabled = false;
                return;
            }

            // Đảm bảo súng dùng băng 10 viên ngay cả khi Scene cũ đang lưu giá trị cũ (6 / 2)
            if (clipCapacity < MinimumClipCapacity) clipCapacity = MinimumClipCapacity;
            if (pickupClipAmmo < MinimumClipCapacity) pickupClipAmmo = MinimumClipCapacity;

            interactionRaycast = GetComponent<InteractionRaycast>();
            fpController = GetComponent<FirstPersonController>();
            playerHealth = GetComponent<PlayerHealth>();
            dnaSystem = GetComponent<DNAAbilitySystem>();
            knifeWeapon = GetComponent<KnifeWeapon>();
            inventoryManager = GetComponent<InventoryManager>();

            if (cameraTransform == null && Camera.main != null)
            {
                cameraTransform = Camera.main.transform;
            }

            if (cameraTransform != null)
            {
                mainCamera = cameraTransform.GetComponent<Camera>();
                if (mainCamera != null)
                {
                    normalFov = mainCamera.fieldOfView;
                    if (mainCamera.nearClipPlane > 0.05f)
                    {
                        mainCamera.nearClipPlane = 0.05f;
                    }
                }
            }

            EnsureHandgunViewmodel();
            SetEquipped(false);
        }

        private void OnEnable()
        {
            if (inventoryManager != null) inventoryManager.OnInventoryChanged += HandleInventoryChanged;
        }

        private void OnDisable()
        {
            if (inventoryManager != null) inventoryManager.OnInventoryChanged -= HandleInventoryChanged;
        }

        private void HandleInventoryChanged()
        {
            if (isEquipped && !isApplyingReload) RefreshWeaponHUD();
        }

        private void EnsureHandgunViewmodel()
        {
            if (cameraTransform == null) return;

            Transform existing = cameraTransform.Find("FPS_Handgun_M1911");
            if (existing != null)
            {
                handgunInstance = existing.gameObject;
                simpleShoot = handgunInstance.GetComponentInChildren<SimpleShoot>();
                return;
            }

            if (handgunPrefab == null)
            {
                WeaponLibrary library = WeaponLibrary.Load();
                if (library != null) handgunPrefab = library.handgunPrefab;
            }

#if UNITY_EDITOR
            if (handgunPrefab == null)
            {
                handgunPrefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(
                    "Assets/evo-dna/wepon/Modern Guns - Handgun/_Prefabs/Handgun Black/M1911 Handgun_Black (Shooting).prefab");
            }
#endif

            if (handgunPrefab != null)
            {
                handgunInstance = Instantiate(handgunPrefab, cameraTransform);
                handgunInstance.name = "FPS_Handgun_M1911";
                handgunInstance.transform.localPosition = hipLocalPos;
                handgunInstance.transform.localEulerAngles = hipLocalEuler;
                handgunInstance.transform.localScale = hipLocalScale;

                Collider[] cols = handgunInstance.GetComponentsInChildren<Collider>();
                for (int i = 0; i < cols.Length; i++)
                {
                    if (cols[i] != null) cols[i].enabled = false;
                }

                simpleShoot = handgunInstance.GetComponentInChildren<SimpleShoot>();
            }
        }

        public void ToggleEquip()
        {
            if (!hasHandgun)
            {
                GameHUDManager.Instance.ShowNotification("Bạn chưa có Súng Lục! Hãy tìm và nhặt Súng.", 2.0f);
                return;
            }

            SetEquipped(!isEquipped);
        }

        public void SetEquipped(bool equippedState)
        {
            isEquipped = hasHandgun && equippedState;
            if (!isEquipped)
            {
                isReloading = false;
                isAiming = false;
                if (mainCamera != null) mainCamera.fieldOfView = normalFov;
            }

            if (handgunInstance != null)
            {
                handgunInstance.SetActive(isEquipped);
            }

            if (isEquipped && knifeWeapon != null && knifeWeapon.IsKnifeEquipped)
            {
                knifeWeapon.SetEquipped(false);
            }

            RefreshWeaponHUD();
        }

        /// <summary>
        /// savedReserve chỉ giữ để tương thích save cũ: đạn dự trữ được khôi phục cùng túi đồ, không cấp lại ở đây.
        /// </summary>
        public void RestoreFromCheckpoint(bool savedHasHandgun, int savedClip, int savedReserve)
        {
            hasHandgun = savedHasHandgun;
            // Save cũ ghi sẵn đạn trong băng dù chưa nhặt súng -> bỏ qua
            currentClipAmmo = savedHasHandgun ? Mathf.Clamp(savedClip, 0, clipCapacity) : 0;
            isReloading = false;
            isAiming = false;
            recoilOffset = 0f;
            SetEquipped(false);
        }

        public void UnlockHandgun()
        {
            // Chỉ cấp đạn ở lần nhặt đầu, nhặt thêm súng khác không được cộng lại
            if (!hasHandgun) currentClipAmmo = Mathf.Clamp(pickupClipAmmo, 0, clipCapacity);
            hasHandgun = true;
            SetEquipped(true);
            GameHUDManager.Instance.ShowNotification($"Đã nhặt Súng Lục! ({currentClipAmmo}/{clipCapacity} | Dự trữ: {ReserveAmmo})  [F] Rút/Cất | [R] Nạp đạn", 2.8f);
        }

        /// <summary>
        /// Chỉ báo số đạn mới. InventoryManager.AddItem gọi hàm này ngay trước khi cộng đạn vào túi.
        /// </summary>
        public void AddAmmo(int amount)
        {
            int newReserve = Mathf.Min(MaxReserveAmmo, ReserveAmmo + Mathf.Max(0, amount));
            GameHUDManager.Instance.ShowNotification($"+{amount} Đạn súng lục (Dự trữ: {newReserve}/{MaxReserveAmmo})", 2.0f);
        }

        private void Update()
        {
            if (GameFlowManager.IsGameplayBlocked) return;

            Keyboard kb = Keyboard.current;
            Mouse mouse = Mouse.current;
            if (kb == null || mouse == null) return;

            bool blockedState = DoorController.IsPasscodePopupOpen ||
                                GameHUDManager.IsAnyOverlayPopupOpen ||
                                (playerHealth != null && (playerHealth.IsDead || playerHealth.IsHealing)) ||
                                (fpController != null && (fpController.IsHidden || fpController.IsDraggingHeavyProp)) ||
                                (interactionRaycast != null && (interactionRaycast.IsCarryingProp || interactionRaycast.IsPlayerHiding || interactionRaycast.IsAbsorbingDNA));

            if (blockedState)
            {
                if (isEquipped && fpController != null && (fpController.IsHidden || fpController.IsDraggingHeavyProp))
                {
                    SetEquipped(false);
                }
                return;
            }

            // GDD Bảng 3.1: Phím F để Trang bị / Cất súng
            if (kb.fKey.wasPressedThisFrame)
            {
                ToggleEquip();
                return;
            }

            if (!isEquipped) return;

            if (isReloading)
            {
                isAiming = false;
                reloadTimer -= Time.deltaTime;
                if (reloadTimer <= 0f)
                {
                    FinishReload();
                }
                UpdateViewmodelTransform();
                return;
            }

            // GDD Bảng 3.1: Phím R để nạp đạn (2 giây)
            if (kb.rKey.wasPressedThisFrame)
            {
                TryStartReload();
                UpdateViewmodelTransform();
                return;
            }

            // GDD Bảng 3.1: Giữ Chuột Phải để ngắm súng
            isAiming = mouse.rightButton.isPressed;

            // GDD: Không thể bắn khi đang chạy nhanh hoặc đang giữ hấp thụ DNA
            bool isSprinting = fpController != null && fpController.IsSprinting;
            bool lookingAtDeadMonster = interactionRaycast != null && interactionRaycast.IsAimingAtAbsorbableMonster;
            if (!isSprinting && !lookingAtDeadMonster && mouse.leftButton.wasPressedThisFrame && Time.time - lastFireTime >= fireCooldown)
            {
                TryFire();
            }

            UpdateViewmodelTransform();
        }

        private void TryFire()
        {
            if (currentClipAmmo <= 0)
            {
                AudioManager.Instance.PlayPistolDryFire();
                if (ReserveAmmo > 0)
                {
                    GameHUDManager.Instance.ShowNotification("Hết đạn trong băng! Bấm [R] để nạp đạn.", 2.0f);
                }
                else
                {
                    GameHUDManager.Instance.ShowNotification("Đã cạn sạch đạn súng lục!", 2.0f);
                }
                return;
            }

            // Hủy tàng hình ngay lập tức khi nổ súng (GDD Bảng 6.4)
            if (dnaSystem != null) dnaSystem.CancelCloakOnAction();

            lastFireTime = Time.time;
            currentClipAmmo--;
            recoilOffset = 1f;
            AudioManager.Instance.PlayPistolFire(transform.position);
            RefreshWeaponHUD();

            float scale = Mathf.Max(0.5f, transform.localScale.y);

            if (simpleShoot != null)
            {
                simpleShoot.TriggerFireEffect(scale);
            }

            if (cameraTransform != null)
            {
                bool armorPiercing = dnaSystem != null && dnaSystem.IsArmorPiercingActive;
                Ray ray = new Ray(cameraTransform.position, cameraTransform.forward);
                // Ưu tiên tia Raycast chính tâm trước để ngắm trúng chính xác Lõi Ký Sinh đỏ trên lưng Boss, sau đó mới fallback SphereCast
                bool hasHit = Physics.Raycast(ray, out RaycastHit hit, fireRange * scale, ~0, QueryTriggerInteraction.Ignore);
                if (!hasHit || (hit.collider.GetComponentInParent<SubjectZeroAI>() == null &&
                                hit.collider.GetComponentInParent<MonsterAI>() == null &&
                                hit.collider.GetComponentInParent<BossGasTrap>() == null &&
                                hit.collider.GetComponentInParent<FuseBoxController>() == null))
                {
                    if (Physics.SphereCast(ray, 0.16f * scale, out RaycastHit sphereHit, fireRange * scale, ~0, QueryTriggerInteraction.Ignore))
                    {
                        if (!hasHit || sphereHit.distance <= hit.distance + 0.35f)
                        {
                            hit = sphereHit;
                            hasHit = true;
                        }
                    }
                }

                if (hasHit)
                {
                    FuseBoxController fuseBox = hit.collider.GetComponentInParent<FuseBoxController>();
                    if (fuseBox != null)
                    {
                        fuseBox.TriggerBreakByWeapon("Súng Lục");
                    }
                    else if (hit.collider.GetComponentInParent<BossGasTrap>() is BossGasTrap gasTrap)
                    {
                        // Sprint 4: Bắn vào bình gas -> xả khí làm choáng Trùm
                        gasTrap.TriggerByShot();
                    }
                    else if (hit.collider.GetComponentInParent<SubjectZeroAI>() is SubjectZeroAI boss)
                    {
                        // Sprint 4: Trùm tự tính giáp / lõi / đạn xuyên giáp và hiện thông báo
                        boss.ReceiveHit(bulletDamage, hit.collider, hit.point, cameraTransform.position, armorPiercing);
                    }
                    else
                    {
                        MonsterAI monster = hit.collider.GetComponentInParent<MonsterAI>();
                        if (monster != null && !monster.IsDead)
                        {
                            bool isBackstab = monster.IsUnawareOfPlayer && Vector3.Dot(monster.transform.forward, transform.forward) > 0.25f;
                            float apMult = armorPiercing ? 2.0f : 1.0f;
                            float finalDamage = (isBackstab ? bulletDamage * 2f : bulletDamage) * apMult;
                            monster.TakeDamage(finalDamage);
                            string tag = armorPiercing ? "ĐẠN XUYÊN GIÁP! " : (isBackstab ? "ĐÁNH LÉN x2! " : string.Empty);
                            GameHUDManager.Instance.ShowNotification($"{tag}Bắn trúng quái! (-{Mathf.RoundToInt(finalDamage)} HP)", 1.8f);
                        }
                    }
                }
            }

            // GDD Bảng 6.5: Tiếng súng thu hút quái trong bán kính 30m
            GameEvents.RaiseNoiseEmitted(transform.position, gunfireNoiseRadius * scale);
        }

        private void TryStartReload()
        {
            if (currentClipAmmo >= clipCapacity)
            {
                GameHUDManager.Instance.ShowNotification("Băng đạn đã đầy!", 1.5f);
                return;
            }

            if (ReserveAmmo <= 0)
            {
                GameHUDManager.Instance.ShowNotification("Không còn đạn dự trữ để nạp!", 1.8f);
                return;
            }

            isReloading = true;
            reloadTimer = reloadDuration;
            AudioManager.Instance.PlayPistolReload();
            RefreshWeaponHUD();
        }

        private void FinishReload()
        {
            isReloading = false;
            int needed = Mathf.Max(0, clipCapacity - currentClipAmmo);
            int toLoad = Mathf.Min(needed, ReserveAmmo);

            if (toLoad > 0 && inventoryManager != null)
            {
                // Chặn sự kiện OnInventoryChanged cập nhật HUD giữa chừng trước khi cộng đạn vào băng
                isApplyingReload = true;
                int consumed = inventoryManager.ConsumeCategoryAmount(ItemCategory.Ammo, toLoad);
                currentClipAmmo = Mathf.Clamp(currentClipAmmo + consumed, 0, clipCapacity);
                isApplyingReload = false;
            }

            RefreshWeaponHUD();
            GameHUDManager.Instance.ShowNotification($"Đã nạp đạn! ({currentClipAmmo}/{clipCapacity} | Dự trữ: {ReserveAmmo})", 1.8f);
        }

        private void RefreshWeaponHUD()
        {
            if (!isEquipped)
            {
                if (knifeWeapon == null || !knifeWeapon.IsKnifeEquipped)
                {
                    GameHUDManager.Instance.SetWeaponHUD(false, string.Empty);
                }
                return;
            }

            string hudText = isReloading
                ? $"SÚNG LỤC: {currentClipAmmo}/{clipCapacity} | Dự trữ: {ReserveAmmo}\n(ĐANG NẠP ĐẠN 2s...)"
                : $"SÚNG LỤC: {currentClipAmmo}/{clipCapacity} | Dự trữ: {ReserveAmmo}  ([Chuột Trái] Bắn | [Chuột Phải] Ngắm | [R] Nạp | [F] Cất)";
            GameHUDManager.Instance.SetWeaponHUD(true, hudText);
        }

        private void UpdateViewmodelTransform()
        {
            if (handgunInstance == null) return;

            recoilOffset = Mathf.MoveTowards(recoilOffset, 0f, Time.deltaTime * 6.5f);

            Vector3 basePos = isAiming ? aimLocalPos : hipLocalPos;
            Vector3 targetPos = basePos + new Vector3(0f, recoilOffset * 0.025f, -recoilOffset * 0.06f);
            Vector3 targetEuler = hipLocalEuler + new Vector3(-recoilOffset * 14f, 0f, 0f);

            if (isReloading)
            {
                float reloadWave = Mathf.Sin((1f - (reloadTimer / reloadDuration)) * Mathf.PI);
                targetPos += new Vector3(-0.05f * reloadWave, -0.08f * reloadWave, 0f);
                targetEuler += new Vector3(25f * reloadWave, 0f, 32f * reloadWave);
            }

            handgunInstance.transform.localPosition = Vector3.Lerp(handgunInstance.transform.localPosition, targetPos, Time.deltaTime * 16f);
            handgunInstance.transform.localRotation = Quaternion.Slerp(handgunInstance.transform.localRotation, Quaternion.Euler(targetEuler), Time.deltaTime * 16f);

            if (mainCamera != null)
            {
                float targetFov = isAiming ? aimFov : normalFov;
                mainCamera.fieldOfView = Mathf.Lerp(mainCamera.fieldOfView, targetFov, Time.deltaTime * 12f);
            }
        }
    }
}
