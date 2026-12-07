using UnityEngine;
using UnityEngine.InputSystem;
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
        [SerializeField] private LayerMask interactLayer = ~0;
        [SerializeField] private Transform cameraTransform;

        private FirstPersonController playerController;
        private InventoryManager inventoryManager;
        private IInteractable currentInteractable;
        private Transform currentInteractableTransform;
        private float stickyTimer;
        private DraggableProp activeCarriedProp;
        private ItemHighlight currentHighlightedItem;
        private HidingSpot activeHidingSpot;
        private string currentPrompt = string.Empty;
        private bool wasInteractTriggeredThisFrame;

        // Zero-GC raycast buffers
        private readonly RaycastHit[] rayHits = new RaycastHit[16];
        private readonly RaycastHit[] sphereHits = new RaycastHit[24];
        private readonly RaycastHit[] losHits = new RaycastHit[12];

        public bool IsCarryingProp => activeCarriedProp != null && activeCarriedProp.IsCarried;
        public bool IsPlayerHiding => activeHidingSpot != null && activeHidingSpot.IsPlayerInside;
        public bool WasInteractTriggeredThisFrame => wasInteractTriggeredThisFrame;

        private void Awake()
        {
            playerController = GetComponent<FirstPersonController>();
            inventoryManager = GetComponent<InventoryManager>();
            if (cameraTransform == null && Camera.main != null)
            {
                cameraTransform = Camera.main.transform;
            }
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

        public void EquipCarriedPropFromBag(DraggableProp prop)
        {
            if (prop == null) return;

            if (activeCarriedProp != null && activeCarriedProp.IsCarried)
            {
                activeCarriedProp.DropProp();
            }

            prop.RetrieveFromInventory(gameObject);
            activeCarriedProp = prop;
        }

        private void Update()
        {
            wasInteractTriggeredThisFrame = false;

            Keyboard kb = Keyboard.current;
            Mouse mouse = Mouse.current;
            if (kb == null || CircuitPuzzleUI.IsPuzzleOpen)
            {
                UpdateItemHighlight(null);
                return;
            } 

            // Phím 1 hoặc F1: Mở / Đóng Bảng Hướng Dẫn Điều Khiển
            if ((kb.digit1Key.wasPressedThisFrame || kb.numpad1Key.wasPressedThisFrame || kb.f1Key.wasPressedThisFrame) && !DoorController.IsPasscodePopupOpen)
            {
                UpdateItemHighlight(null);
                GameHUDManager.Instance.ToggleHelpPopup();
                return;
            }

            // Phím Tab hoặc I: Mở / Đóng Túi Đồ
            if ((kb.tabKey.wasPressedThisFrame || kb.iKey.wasPressedThisFrame) && !DoorController.IsPasscodePopupOpen)
            {
                UpdateItemHighlight(null);
                GameHUDManager.Instance.ToggleInventoryPopup();
                return;
            }

            // Phím ESC: Đóng popup Túi đồ hoặc Hướng dẫn nếu đang mở
            if (kb.escapeKey.wasPressedThisFrame && GameHUDManager.IsAnyOverlayPopupOpen)
            {
                GameHUDManager.Instance.CloseAllOverlayPopups();
                return;
            }

            if (cameraTransform == null || DoorController.IsAnyDoorCapturingInput || GameHUDManager.IsAnyOverlayPopupOpen)
            {
                UpdateItemHighlight(null);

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

            // 1. Nếu đang trốn trong điểm ẩn nấp -> bấm F để chui ra
            if (activeHidingSpot != null && activeHidingSpot.IsPlayerInside)
            {
                UpdateItemHighlight(null);
                currentInteractable = activeHidingSpot;
                UpdatePromptUI(activeHidingSpot.GetInteractPrompt());
                if (kb.fKey.wasPressedThisFrame)
                {
                    wasInteractTriggeredThisFrame = true;
                    activeHidingSpot.Interact(gameObject);
                    activeHidingSpot = null;
                }
                return;
            }

            // 2. Nếu đang cầm đồ vật trên tay -> 2 lựa chọn chính: [T] Cất vào Túi đồ  |  [F] Đặt xuống  |  [G / Chuột Trái] Ném
            // Lấy nhanh vật phẩm từ túi đồ bằng phím 1–9
            int quickSlot = -1;

            if (kb.digit1Key.wasPressedThisFrame) quickSlot = 0;
            else if (kb.digit2Key.wasPressedThisFrame) quickSlot = 1;
            else if (kb.digit3Key.wasPressedThisFrame) quickSlot = 2;
            else if (kb.digit4Key.wasPressedThisFrame) quickSlot = 3;
            else if (kb.digit5Key.wasPressedThisFrame) quickSlot = 4;
            else if (kb.digit6Key.wasPressedThisFrame) quickSlot = 5;
            else if (kb.digit7Key.wasPressedThisFrame) quickSlot = 6;
            else if (kb.digit8Key.wasPressedThisFrame) quickSlot = 7;
            else if (kb.digit9Key.wasPressedThisFrame) quickSlot = 8;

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
                    GameHUDManager.Instance.ShowNotification(
                        "Hãy cất hoặc đặt vật phẩm đang cầm xuống trước!",
                        2f
                    );
                }

                return;
            }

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
                else if (kb.fKey.wasPressedThisFrame)
                {
                    wasInteractTriggeredThisFrame = true;
                    activeCarriedProp.DropProp();
                    activeCarriedProp = null;
                }
                else if (kb.gKey.wasPressedThisFrame || (mouse != null && mouse.leftButton.wasPressedThisFrame))
                {
                    wasInteractTriggeredThisFrame = true;
                    activeCarriedProp.ThrowProp(cameraTransform.forward);
                    activeCarriedProp = null;
                }
                return;
            }

            // 3. Quét trực tiếp theo tia nhìn (ưu tiên vật tương tác trong vùng tâm ngắm + chống nhấp nháy khi quay chuột)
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

            if (currentInteractable != null && kb.fKey.wasPressedThisFrame)
            {
                wasInteractTriggeredThisFrame = true;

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
                nextHighlight =
                    target.GetComponentInParent<ItemHighlight>();
            }

            // Không thay đổi nếu vẫn đang ngắm cùng vật phẩm
            if (currentHighlightedItem == nextHighlight)
                return;

            // Trả vật phẩm cũ về màu trắng
            if (currentHighlightedItem != null)
            {
                currentHighlightedItem.SetFocused(false);
            }

            currentHighlightedItem = nextHighlight;

            // Chuyển vật phẩm mới sang màu vàng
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

            // Tia 2: SphereCastNonAlloc hình ống mềm giúp bắt nhạy vật nhỏ trên bàn/sàn (không bị mặt bàn chặn mất vật phẩm)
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

                // Ưu tiên vật nằm sát tâm ngắm nhất, sau đó ưu tiên vật gần hơn (và ưu tiên PickupItem nhỏ trên bàn)
                float priorityBonus = cand is PickupItem ? -4.0f : 0f;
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

            // Chặn nếu có tường/vật cản đứng hẳn trước vật phẩm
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
