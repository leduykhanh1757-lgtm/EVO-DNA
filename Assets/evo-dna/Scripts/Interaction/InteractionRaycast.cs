using UnityEngine;
using UnityEngine.InputSystem;
using EvoDNA.AI;
using EvoDNA.Audio;
using EvoDNA.Combat;
using EvoDNA.Player;
using EvoDNA.Systems;
using EvoDNA.UI;

namespace EvoDNA.Interaction
{
    [DefaultExecutionOrder(50)]
    public class InteractionRaycast : MonoBehaviour
    {
        [Header("Direct Line-of-Sight Raycast Settings")]
        [SerializeField] private float interactDistance = 3.2f;
        [SerializeField] private float assistConeRadius = 0.24f;
        [SerializeField] private float stickyGraceSeconds = 0.14f;
        [SerializeField] private float dnaAbsorbMaxDistance = 1.85f;
        [SerializeField] private float dnaAbsorbHoldDuration = 2.0f;
        [SerializeField] private LayerMask interactLayer = ~0;
        [SerializeField] private Transform cameraTransform;

        private FirstPersonController playerController;
        private PlayerHealth playerHealth;
        private InventoryManager inventoryManager;
        private DNAAbilitySystem dnaSystem;
        private KnifeWeapon knifeWeapon;
        private HandgunWeapon handgunWeapon;

        private IInteractable currentInteractable;
        private Transform currentInteractableTransform;
        private float stickyTimer;
        private DraggableProp activeCarriedProp;
        private DraggableProp activeHeavyDragProp;
        private ItemHighlight currentHighlightedItem;
        private HidingSpot activeHidingSpot;
        private string currentPrompt = string.Empty;
        private bool wasInteractTriggeredThisFrame;

        // 2-second Hold-LMB DNA absorption state (GDD Hình 6.1)
        private MonsterAI absorbingTargetMonster;
        private float absorbHoldElapsed;

        // Zero-GC raycast buffers
        private readonly RaycastHit[] rayHits = new RaycastHit[16];
        private readonly RaycastHit[] sphereHits = new RaycastHit[24];
        private readonly RaycastHit[] losHits = new RaycastHit[12];

        public bool IsCarryingProp => (activeCarriedProp != null && activeCarriedProp.IsCarried) ||
                                      (activeHeavyDragProp != null && activeHeavyDragProp.IsHeavyDragging);
        public bool IsPlayerHiding => activeHidingSpot != null && activeHidingSpot.IsPlayerInside;
        public bool IsAbsorbingDNA => absorbingTargetMonster != null;
        public bool IsAimingAtAbsorbableMonster => currentInteractable is MonsterAI m && m.CanBeAbsorbed;
        public bool WasInteractTriggeredThisFrame => wasInteractTriggeredThisFrame;

        private void Awake()
        {
            playerController = GetComponent<FirstPersonController>();
            playerHealth = GetComponent<PlayerHealth>();
            inventoryManager = GetComponent<InventoryManager>();
            dnaSystem = GetComponent<DNAAbilitySystem>();
            knifeWeapon = GetComponent<KnifeWeapon>();
            handgunWeapon = GetComponent<HandgunWeapon>();

            if (cameraTransform == null && Camera.main != null)
            {
                cameraTransform = Camera.main.transform;
            }
        }

        private void OnEnable()
        {
            GameEvents.OnPlayerDamaged += HandlePlayerDamaged;
            GameEvents.OnPlayerDied += HandlePlayerDied;
        }

        private void OnDisable()
        {
            GameEvents.OnPlayerDamaged -= HandlePlayerDamaged;
            GameEvents.OnPlayerDied -= HandlePlayerDied;
        }

        private void Start()
        {
            GameHUDManager hud = GameHUDManager.Instance;
            hud.BindPlayerReferences(playerController, inventoryManager, this);
            if (inventoryManager != null)
            {
                hud.RefreshInventoryUI(inventoryManager);
            }
        }

        private void HandlePlayerDamaged(float dmg)
        {
            if (absorbingTargetMonster != null)
            {
                CancelDnaAbsorption("Bị tấn công! Hủy quá trình hấp thụ DNA.");
            }
        }

        private void HandlePlayerDied()
        {
            CancelDnaAbsorption();
            if (activeHeavyDragProp != null)
            {
                activeHeavyDragProp.StopHeavyDrag();
                activeHeavyDragProp = null;
            }
            if (activeCarriedProp != null && activeCarriedProp.IsCarried)
            {
                activeCarriedProp.DropProp();
                activeCarriedProp = null;
            }
            activeHidingSpot = null;
        }

        public void EquipCarriedPropFromBag(DraggableProp prop)
        {
            if (prop == null) return;

            if (activeCarriedProp != null && activeCarriedProp.IsCarried)
            {
                activeCarriedProp.DropProp();
            }

            if (knifeWeapon != null && knifeWeapon.IsKnifeEquipped) knifeWeapon.SetEquipped(false);
            if (handgunWeapon != null && handgunWeapon.IsEquipped) handgunWeapon.SetEquipped(false);

            prop.RetrieveFromInventory(gameObject);
            activeCarriedProp = prop;
        }

        private void Update()
        {
            wasInteractTriggeredThisFrame = false;

            if (GameFlowManager.IsGameplayBlocked)
            {
                UpdateItemHighlight(null);
                CancelDnaAbsorption();
                return;
            }

            Keyboard kb = Keyboard.current;
            Mouse mouse = Mouse.current;
            if (kb == null || CircuitPuzzleUI.IsPuzzleOpen)
            {
                UpdateItemHighlight(null);
                CancelDnaAbsorption();
                return;
            }

            // Phím F1: Mở / Đóng Bảng Hướng Dẫn Điều Khiển (phím 1-9 dùng cho Thanh Hành Trang chuẩn GDD)
            if (kb.f1Key.wasPressedThisFrame && !DoorController.IsPasscodePopupOpen)
            {
                UpdateItemHighlight(null);
                GameHUDManager.Instance.ToggleHelpPopup();
                return;
            }

            // Phím Tab hoặc I: Mở / Đóng Hành Trang mở rộng & Danh sách Tài liệu
            if ((kb.tabKey.wasPressedThisFrame || kb.iKey.wasPressedThisFrame) && !DoorController.IsPasscodePopupOpen)
            {
                UpdateItemHighlight(null);
                GameHUDManager.Instance.ToggleInventoryPopup();
                return;
            }

            if (cameraTransform == null || DoorController.IsAnyDoorCapturingInput || GameHUDManager.IsAnyOverlayPopupOpen)
            {
                UpdateItemHighlight(null);
                CancelDnaAbsorption();

                if (!string.IsNullOrEmpty(currentPrompt))
                {
                    currentPrompt = string.Empty;
                    if (!DoorController.IsAnyDoorCapturingInput)
                    {
                        GameHUDManager.Instance.SetInteractPrompt(string.Empty);
                    }
                }
                return;
            }

            // 1. Nếu đang trốn trong điểm ẩn nấp -> bấm [E] để chui ra (GDD Bảng 3.1)
            if (activeHidingSpot != null && activeHidingSpot.IsPlayerInside)
            {
                UpdateItemHighlight(null);
                currentInteractable = activeHidingSpot;
                UpdatePromptUI(activeHidingSpot.GetInteractPrompt());
                if (kb.eKey.wasPressedThisFrame)
                {
                    wasInteractTriggeredThisFrame = true;
                    activeHidingSpot.Interact(gameObject);
                    activeHidingSpot = null;
                }
                return;
            }
            else if (activeHidingSpot != null && !activeHidingSpot.IsPlayerInside)
            {
                // Bị quái lôi ra ngoài -> tự xóa tham chiếu
                activeHidingSpot = null;
            }

            // 2. Nếu đang giữ Chuột Trái kéo/đẩy vật nặng (GDD Bảng 3.2 - giảm 50% tốc độ)
            if (activeHeavyDragProp != null)
            {
                UpdateItemHighlight(null);
                UpdatePromptUI(activeHeavyDragProp.GetInteractPrompt());
                if (mouse == null || !mouse.leftButton.isPressed || !activeHeavyDragProp.IsHeavyDragging)
                {
                    activeHeavyDragProp.StopHeavyDrag();
                    activeHeavyDragProp = null;
                    UpdatePromptUI(string.Empty);
                }
                return;
            }

            // 3. Nếu đang giữ Chuột Trái 2s hấp thụ DNA từ xác quái (GDD Hình 6.1)
            if (absorbingTargetMonster != null)
            {
                UpdateDnaAbsorptionHold(mouse);
                return;
            }

            // 4. Chọn nhanh ô hành trang 1-9 (GDD Bảng 3.1)
            int quickSlot = ReadQuickSlotKey(kb);
            if (quickSlot >= 0)
            {
                UpdateItemHighlight(null);
                if (!IsCarryingProp)
                {
                    wasInteractTriggeredThisFrame = true;
                    GameHUDManager.Instance.RefreshInventoryUI(inventoryManager);
                    GameHUDManager.Instance.HandleInventorySlotClicked(quickSlot);
                }
                else
                {
                    GameHUDManager.Instance.ShowNotification("Hãy cất [T] hoặc đặt [E] vật phẩm đang cầm xuống trước!", 2.0f);
                }
                return;
            }

            // 5. Nếu đang cầm đồ vật trên tay -> [T] Cất Túi đồ | [E] Đặt xuống | [G / Chuột Trái] Ném
            if (activeCarriedProp != null && activeCarriedProp.IsCarried)
            {
                UpdateItemHighlight(null);
                currentInteractable = activeCarriedProp;
                UpdatePromptUI(activeCarriedProp.GetInteractPrompt());

                if (kb.tKey.wasPressedThisFrame && activeCarriedProp.CanStoreInInventory)
                {
                    wasInteractTriggeredThisFrame = true;
                    if (activeCarriedProp.StoreInInventory(gameObject))
                    {
                        activeCarriedProp = null;
                        UpdatePromptUI(string.Empty);
                    }
                }
                else if (kb.eKey.wasPressedThisFrame)
                {
                    wasInteractTriggeredThisFrame = true;
                    activeCarriedProp.DropProp();
                    activeCarriedProp = null;
                }
                else if (kb.gKey.wasPressedThisFrame || (mouse != null && mouse.leftButton.wasPressedThisFrame))
                {
                    wasInteractTriggeredThisFrame = true;
                    if (dnaSystem != null) dnaSystem.CancelCloakOnAction();
                    activeCarriedProp.ThrowProp(cameraTransform.forward);
                    activeCarriedProp = null;
                }
                return;
            }

            // 6. Phím G khi tay trống: Lấy nhanh bình hóa chất / chai lọ từ hành trang và ném ngay (GDD Bảng 3.1)
            if (kb.gKey.wasPressedThisFrame && inventoryManager != null)
            {
                DraggableProp throwable = inventoryManager.TryTakeSelectedThrowableProp();
                if (throwable != null)
                {
                    wasInteractTriggeredThisFrame = true;
                    if (dnaSystem != null) dnaSystem.CancelCloakOnAction();
                    throwable.RetrieveFromInventory(gameObject);
                    throwable.ThrowProp(cameraTransform.forward);
                    return;
                }
            }

            // 7. Quét trực tiếp theo tia nhìn (ưu tiên vật tương tác trong tâm ngắm + chống nhấp nháy)
            float scale = Mathf.Max(0.1f, transform.localScale.y);
            IInteractable found = FindDirectLineOfSightInteractable(scale, out Transform foundTransform);

            if (found != null)
            {
                currentInteractable = found;
                currentInteractableTransform = foundTransform;
                stickyTimer = stickyGraceSeconds;
            }
            else if (currentInteractable != null && stickyTimer > 0f && IsStickyTargetStillValid(scale))
            {
                stickyTimer -= Time.deltaTime;
            }
            else
            {
                currentInteractable = null;
                currentInteractableTransform = null;
                stickyTimer = 0f;
            }

            UpdatePromptUI(currentInteractable != null ? currentInteractable.GetInteractPrompt() : string.Empty);
            UpdateItemHighlight(currentInteractable != null ? currentInteractableTransform : null);

            if (currentInteractable == null) return;

            // 8A. Bắt đầu giữ Chuột Trái 2s hấp thụ DNA nếu đang nhìn vào xác quái (<= 1.5m)
            if (mouse != null && mouse.leftButton.wasPressedThisFrame && currentInteractable is MonsterAI deadMonster && deadMonster.CanBeAbsorbed)
            {
                float distToMonster = Vector3.Distance(transform.position, deadMonster.transform.position);
                if (distToMonster > dnaAbsorbMaxDistance * scale)
                {
                    GameHUDManager.Instance.ShowNotification("Hãy lại gần xác quái hơn (trong phạm vi 1.5m) để hấp thụ DNA!", 2.0f);
                }
                else if (playerHealth != null && playerHealth.IsUnderAttack)
                {
                    GameHUDManager.Instance.ShowNotification("Đang bị tấn công! Không thể hấp thụ DNA lúc này.", 2.0f);
                }
                else
                {
                    BeginDnaAbsorption(deadMonster);
                }
                return;
            }

            // 8B. Giữ Chuột Trái kéo/đẩy vật nặng (khi không cầm vũ khí)
            bool holdingWeapon = (knifeWeapon != null && knifeWeapon.IsKnifeEquipped) ||
                                 (handgunWeapon != null && handgunWeapon.IsEquipped);
            if (!holdingWeapon && mouse != null && mouse.leftButton.wasPressedThisFrame && currentInteractable is DraggableProp dragTarget)
            {
                wasInteractTriggeredThisFrame = true;
                if (dnaSystem != null) dnaSystem.CancelCloakOnAction();
                activeHeavyDragProp = dragTarget;
                activeHeavyDragProp.StartHeavyDrag(gameObject);
                UpdateItemHighlight(null);
                return;
            }

            // 8C. Phím E: Tương tác chuẩn GDD (Nhặt vật phẩm / Đọc tài liệu / Trốn / Nhặt đồ)
            if (kb.eKey.wasPressedThisFrame)
            {
                wasInteractTriggeredThisFrame = true;
                if (dnaSystem != null) dnaSystem.CancelCloakOnAction();

                if (currentInteractable is HidingSpot hs)
                {
                    activeHidingSpot = hs;
                }
                else if (currentInteractable is DraggableProp dp)
                {
                    activeCarriedProp = dp;
                }

                IInteractable toTrigger = currentInteractable;
                currentInteractable = null;
                currentInteractableTransform = null;
                stickyTimer = 0f;
                UpdateItemHighlight(null);
                toTrigger.Interact(gameObject);
            }
        }

        private void BeginDnaAbsorption(MonsterAI monster)
        {
            absorbingTargetMonster = monster;
            absorbHoldElapsed = 0f;
            if (dnaSystem != null) dnaSystem.CancelCloakOnAction();
            if (playerController != null) playerController.SetAbsorbingLock(true);
            AudioManager.Instance.SetDnaChargeLoop(true);
            GameHUDManager.Instance.SetActionProgress(true, "Đang hấp thụ DNA (Giữ Chuột Trái 2s)...", 0f);
        }

        private void UpdateDnaAbsorptionHold(Mouse mouse)
        {
            if (absorbingTargetMonster == null || !absorbingTargetMonster.CanBeAbsorbed ||
                mouse == null || !mouse.leftButton.isPressed)
            {
                CancelDnaAbsorption("Đã hủy hấp thụ DNA (thả chuột sớm).");
                return;
            }

            float dist = Vector3.Distance(transform.position, absorbingTargetMonster.transform.position);
            if (dist > dnaAbsorbMaxDistance * 1.25f)
            {
                CancelDnaAbsorption("Quá xa xác quái — Đã hủy hấp thụ DNA.");
                return;
            }

            absorbHoldElapsed += Time.deltaTime;
            float progress = Mathf.Clamp01(absorbHoldElapsed / Mathf.Max(0.2f, dnaAbsorbHoldDuration));
            GameHUDManager.Instance.SetActionProgress(true, "Đang hấp thụ DNA quái vật...", progress);

            if (absorbHoldElapsed >= dnaAbsorbHoldDuration)
            {
                MonsterAI finishedMonster = absorbingTargetMonster;
                CancelDnaAbsorption();
                if (dnaSystem != null)
                {
                    dnaSystem.RequestAbsorbFromMonster(finishedMonster);
                }
            }
        }

        private void CancelDnaAbsorption(string notifyMsg = "")
        {
            if (absorbingTargetMonster == null) return;
            absorbingTargetMonster = null;
            absorbHoldElapsed = 0f;
            if (AudioManager.HasInstance) AudioManager.Instance.SetDnaChargeLoop(false);
            if (playerController != null) playerController.SetAbsorbingLock(false);
            GameHUDManager.Instance.SetActionProgress(false, string.Empty, 0f);
            if (!string.IsNullOrEmpty(notifyMsg))
            {
                GameHUDManager.Instance.ShowNotification(notifyMsg, 1.8f);
            }
        }

        private static int ReadQuickSlotKey(Keyboard kb)
        {
            if (kb.digit1Key.wasPressedThisFrame) return 0;
            if (kb.digit2Key.wasPressedThisFrame) return 1;
            if (kb.digit3Key.wasPressedThisFrame) return 2;
            if (kb.digit4Key.wasPressedThisFrame) return 3;
            if (kb.digit5Key.wasPressedThisFrame) return 4;
            if (kb.digit6Key.wasPressedThisFrame) return 5;
            if (kb.digit7Key.wasPressedThisFrame) return 6;
            if (kb.digit8Key.wasPressedThisFrame) return 7;
            if (kb.digit9Key.wasPressedThisFrame) return 8;
            return -1;
        }

        private bool IsStickyTargetStillValid(float scale)
        {
            if (currentInteractableTransform == null || !currentInteractableTransform.gameObject.activeInHierarchy)
            {
                return false;
            }

            string prompt = currentInteractable.GetInteractPrompt();
            if (string.IsNullOrEmpty(prompt)) return false;

            Vector3 targetPos = GetTargetAimCenter(currentInteractableTransform);
            Vector3 toTarget = targetPos - cameraTransform.position;
            float maxDist = interactDistance * scale * 1.12f;
            if (toTarget.sqrMagnitude > maxDist * maxDist) return false;

            float angle = Vector3.Angle(cameraTransform.forward, toTarget);
            if (angle > 26f) return false;

            return HasUnobstructedLineOfSight(currentInteractableTransform, targetPos);
        }

        private void UpdateItemHighlight(Transform target)
        {
            ItemHighlight nextHighlight = null;

            if (target != null)
            {
                nextHighlight = target.GetComponentInParent<ItemHighlight>();
            }

            if (currentHighlightedItem == nextHighlight)
                return;

            if (currentHighlightedItem != null)
            {
                currentHighlightedItem.SetFocused(false);
            }

            currentHighlightedItem = nextHighlight;

            if (currentHighlightedItem != null)
            {
                currentHighlightedItem.SetFocused(true);
            }
        }

        private void UpdatePromptUI(string newPrompt)
        {
            currentPrompt = newPrompt;
            GameHUDManager.Instance.SetInteractPrompt(currentPrompt);
        }

        private IInteractable FindDirectLineOfSightInteractable(float scale, out Transform targetTransform)
        {
            targetTransform = null;
            float maxDist = interactDistance * scale;
            Vector3 origin = cameraTransform.position;
            Vector3 forward = cameraTransform.forward;

            // Tia 1: RaycastNonAlloc trực tiếp từ tâm ngắm (bỏ qua chính thân Player)
            int directCount = Physics.RaycastNonAlloc(origin, forward, rayHits, maxDist, interactLayer, QueryTriggerInteraction.Ignore);
            float nearestDirectWall = maxDist;
            IInteractable directBest = null;
            Transform directBestTransform = null;
            float directBestDist = maxDist + 1f;

            for (int i = 0; i < directCount; i++)
            {
                RaycastHit h = rayHits[i];
                if (IsSelfCollider(h.collider)) continue;

                IInteractable cand = ExtractValidInteractable(h, out Transform candTrans);
                if (cand != null)
                {
                    if (h.distance < directBestDist)
                    {
                        directBestDist = h.distance;
                        directBest = cand;
                        directBestTransform = candTrans;
                    }
                }
                else if (h.distance < nearestDirectWall)
                {
                    nearestDirectWall = h.distance;
                }
            }

            if (directBest != null && directBestDist <= nearestDirectWall + 0.05f)
            {
                targetTransform = directBestTransform;
                return directBest;
            }

            // Tia 2: SphereCastNonAlloc hình ống mềm giúp bắt nhạy vật nhỏ trên bàn/sàn
            int sphereCount = Physics.SphereCastNonAlloc(origin, assistConeRadius * scale, forward, sphereHits, maxDist, interactLayer, QueryTriggerInteraction.Ignore);
            IInteractable bestCandidate = null;
            Transform bestTransform = null;
            float bestScore = float.MaxValue;

            for (int i = 0; i < sphereCount; i++)
            {
                RaycastHit h = sphereHits[i];
                if (IsSelfCollider(h.collider)) continue;

                IInteractable cand = ExtractValidInteractable(h, out Transform candTrans);
                if (cand == null || candTrans == null) continue;

                Vector3 aimPoint = GetTargetAimCenter(candTrans);
                Vector3 toTarget = aimPoint - origin;
                float dist = toTarget.magnitude;
                if (dist > maxDist || dist < 0.05f) continue;

                float angle = Vector3.Angle(forward, toTarget / dist);
                if (angle > 22f) continue;

                if (!HasUnobstructedLineOfSight(candTrans, aimPoint)) continue;

                float priorityBonus = (cand is PickupItem || cand is DocumentItem) ? -4.0f : 0f;
                float score = angle * 1.4f + dist * 2.0f + priorityBonus;
                if (score < bestScore)
                {
                    bestScore = score;
                    bestCandidate = cand;
                    bestTransform = candTrans;
                }
            }

            targetTransform = bestTransform;
            return bestCandidate;
        }

        private bool IsSelfCollider(Collider col)
        {
            return col == null || col.transform == transform || col.transform.IsChildOf(transform);
        }

        private Vector3 GetTargetAimCenter(Transform target)
        {
            Renderer r = target.GetComponentInChildren<Renderer>();
            if (r != null) return r.bounds.center;
            Collider c = target.GetComponentInChildren<Collider>();
            if (c != null) return c.bounds.center;
            return target.position;
        }

        private bool HasUnobstructedLineOfSight(Transform targetRoot, Vector3 aimPoint)
        {
            Vector3 origin = cameraTransform.position;
            Vector3 dir = aimPoint - origin;
            float dist = dir.magnitude;
            if (dist <= 0.05f) return true;

            int count = Physics.RaycastNonAlloc(origin, dir / dist, losHits, dist, interactLayer, QueryTriggerInteraction.Ignore);
            float nearestBlocker = dist;
            float nearestSelfTarget = dist;

            for (int i = 0; i < count; i++)
            {
                Collider c = losHits[i].collider;
                if (IsSelfCollider(c)) continue;

                if (c.transform == targetRoot || c.transform.IsChildOf(targetRoot) || targetRoot.IsChildOf(c.transform))
                {
                    if (losHits[i].distance < nearestSelfTarget) nearestSelfTarget = losHits[i].distance;
                }
                else
                {
                    if (losHits[i].distance < nearestBlocker) nearestBlocker = losHits[i].distance;
                }
            }

            return nearestBlocker >= nearestSelfTarget - 0.08f;
        }

        private IInteractable ExtractValidInteractable(RaycastHit hit, out Transform interactableTransform)
        {
            interactableTransform = null;
            if (hit.collider == null) return null;

            IInteractable candidate = hit.collider.GetComponentInParent<IInteractable>();
            if (candidate == null) return null;

            string p = candidate.GetInteractPrompt();
            if (string.IsNullOrEmpty(p)) return null;

            if (candidate is Component comp)
            {
                interactableTransform = comp.transform;
            }

            if (candidate is HidingSpot hs)
            {
                hs.SetInteractionHitPoint(hit.point);
            }

            return candidate;
        }
    }
}
