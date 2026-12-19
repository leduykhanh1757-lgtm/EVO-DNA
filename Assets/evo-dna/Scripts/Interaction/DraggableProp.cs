using UnityEngine;
using UnityEngine.AI;
using EvoDNA.Audio;
using EvoDNA.Player;
using EvoDNA.AI;
using EvoDNA.Systems;
using EvoDNA.UI;

namespace EvoDNA.Interaction
{
    public class DraggableProp : MonoBehaviour, IInteractable
    {
        [Header("Carry, Throw & Bag Settings")]
        [SerializeField] private string propName = "Đồ vật";
        [SerializeField] private bool canStoreInInventory = true;
        [SerializeField] private string itemId = string.Empty;
        [SerializeField] private ItemCategory itemCategory = ItemCategory.Tool;
        [SerializeField] private float followSpeed = 16f;
        [SerializeField] private float throwSpeed = 13f;
        [SerializeField] private float throwGravity = 22f;
        [SerializeField] private float throwDamage = 25f;

        private Renderer propRenderer;
        private Collider[] propColliders;
        private Transform holderCamera;
        private GameObject currentInteractor;

        private Vector3 centerToPivotOffset;
        private Vector3 propExtents;
        private float horizontalRadius;
        private float bottomToPivotY;
        private float holdDistance;
        private float defaultFloorY;

        private bool isCarried;
        private bool isHeavyDragging;
        private bool isThrown;
        private Vector3 throwVelocity;
        private float throwTimer;

        private NavMeshObstacle propNavObstacle;
        private Transform navObstacleTransform;

        private readonly RaycastHit[] castHits = new RaycastHit[16];
        private readonly Collider[] overlapHits = new Collider[16];

        public bool IsCarried => isCarried;
        public bool IsHeavyDragging => isHeavyDragging;
        public string PropName => propName;
        public bool CanStoreInInventory => canStoreInInventory;
        public ItemCategory Category => itemCategory;
        public string ItemId => string.IsNullOrEmpty(itemId) ? $"prop_{propName.ToLowerInvariant().Replace(' ', '_')}" : itemId;

        private void Awake()
        {
            propRenderer = GetComponentInChildren<Renderer>();
            propColliders = GetComponentsInChildren<Collider>();
            float worldScale = GetWorldScale();

            if (propRenderer != null)
            {
                Bounds b = propRenderer.bounds;
                // Nếu Mesh trong FBX là một cụm gộp nhiều phòng -> thay BoxCollider bằng MeshCollider và hủy DraggableProp
                float maxSinglePropExtent = 3.2f * worldScale;
                if (b.extents.x > maxSinglePropExtent || b.extents.z > maxSinglePropExtent)
                {
                    BoxCollider[] boxes = GetComponents<BoxCollider>();
                    for (int i = 0; i < boxes.Length; i++)
                    {
                        Destroy(boxes[i]);
                    }

                    if (GetComponent<MeshCollider>() == null)
                    {
                        MeshFilter mf = GetComponent<MeshFilter>();
                        if (mf != null && mf.sharedMesh != null)
                        {
                            MeshCollider mc = gameObject.AddComponent<MeshCollider>();
                            mc.sharedMesh = mf.sharedMesh;
                        }
                    }

                    Destroy(this);
                    return;
                }

                centerToPivotOffset = transform.position - b.center;
                propExtents = b.extents;
                horizontalRadius = Mathf.Max(0.08f * worldScale, Mathf.Max(propExtents.x, propExtents.z));
                bottomToPivotY = transform.position.y - b.min.y;
                defaultFloorY = b.min.y;
            }
            else
            {
                centerToPivotOffset = Vector3.zero;
                propExtents = new Vector3(0.25f * worldScale, 0.35f * worldScale, 0.25f * worldScale);
                horizontalRadius = 0.25f * worldScale;
                bottomToPivotY = 0f;
                defaultFloorY = transform.position.y;
            }

            CreatePropNavMeshObstacle(worldScale);
        }

        private void CreatePropNavMeshObstacle(float worldScale)
        {
            GameObject obsObj = new GameObject($"PropNavObstacle_{gameObject.name}");
            navObstacleTransform = obsObj.transform;
            navObstacleTransform.SetPositionAndRotation(transform.position - centerToPivotOffset, Quaternion.identity);

            propNavObstacle = obsObj.AddComponent<NavMeshObstacle>();
            propNavObstacle.shape = NavMeshObstacleShape.Box;
            propNavObstacle.center = Vector3.zero;
            propNavObstacle.size = new Vector3(
                Mathf.Max(0.22f * worldScale, propExtents.x * 2.02f),
                Mathf.Max(0.35f * worldScale, propExtents.y * 2.02f),
                Mathf.Max(0.22f * worldScale, propExtents.z * 2.02f)
            );
            propNavObstacle.carving = true;
            propNavObstacle.carveOnlyStationary = false;
            propNavObstacle.carvingMoveThreshold = Mathf.Max(0.05f, 0.08f * worldScale);
            propNavObstacle.carvingTimeToStationary = 0.1f;
            propNavObstacle.enabled = true;
        }

        private void OnDestroy()
        {
            if (navObstacleTransform != null)
            {
                Destroy(navObstacleTransform.gameObject);
            }
        }

        public Vector3 GetWorldCenter()
        {
            return transform.position - centerToPivotOffset;
        }

        public string GetInteractPrompt()
        {
            if (isHeavyDragging)
            {
                return $"[Đang kéo/đẩy {propName}] Thả Chuột Trái để buông";
            }

            if (!isCarried)
            {
                return $"[E] Nhặt {propName}  |  [Giữ Chuột Trái] Kéo/Đẩy";
            }

            return canStoreInInventory
                ? $"[T] Cất {propName} vào Túi đồ  |  [E] Đặt xuống  |  [G / Chuột Trái] Ném"
                : $"[E] Đặt {propName} xuống  |  [G / Chuột Trái] Ném";
        }

        /// <summary>
        /// GDD Bảng 3.2 & 8.11: Giữ Chuột Trái để kéo/đẩy đồ vật (giảm 50% tốc độ di chuyển) để chắn cửa làm chậm quái.
        /// </summary>
        public void StartHeavyDrag(GameObject interactor)
        {
            if (isCarried || isHeavyDragging || interactor == null) return;

            BeginCarry(interactor);
            if (!isCarried) return;

            isHeavyDragging = true;
            FirstPersonController fp = interactor.GetComponent<FirstPersonController>();
            if (fp != null) fp.SetDraggingHeavyProp(true);
            AudioManager.Instance.SetHeavyDragLoop(true, transform.position);
            GameEvents.RaiseNoiseEmitted(transform.position, 4.5f);
        }

        public void StopHeavyDrag()
        {
            if (!isHeavyDragging) return;

            isHeavyDragging = false;
            if (AudioManager.HasInstance) AudioManager.Instance.SetHeavyDragLoop(false, transform.position);
            if (currentInteractor != null)
            {
                FirstPersonController fp = currentInteractor.GetComponent<FirstPersonController>();
                if (fp != null) fp.SetDraggingHeavyProp(false);
            }
            DropProp();
        }

        public bool StoreInInventory(GameObject interactor)
        {
            if (!canStoreInInventory || interactor == null) return false;

            InventoryManager inv = interactor.GetComponent<InventoryManager>();
            if (inv == null) inv = interactor.AddComponent<InventoryManager>();

            // Kiểm tra trước khi đổi trạng thái: túi không nhận được -> vật vẫn nằm trên tay
            if (!inv.CanAddItem(ItemId, itemCategory, 1))
            {
                GameHUDManager.Instance.ShowNotification(
                    "Hành trang đã đầy hoặc đạt giới hạn vật phẩm này!", 2.2f);
                return false;
            }

            isCarried = false;
            isThrown = false;
            holderCamera = null;
            SetCollidersEnabled(false);

            inv.StoreCarriedProp(this);
            AudioManager.Instance.PlayItemPickup();
            GameHUDManager.Instance.ShowNotification($"Đã cất {propName} vào Túi đồ! (Bấm [Tab] để xem)", 2.0f);
            gameObject.SetActive(false);
            return true;
        }

        public void RetrieveFromInventory(GameObject interactor)
        {
            if (interactor == null) return;

            FirstPersonController fp = interactor.GetComponent<FirstPersonController>();
            Transform cam = (fp != null && fp.CameraRoot != null) ? fp.CameraRoot : (Camera.main != null ? Camera.main.transform : interactor.transform);
            float scale = fp != null ? Mathf.Max(0.1f, fp.PlayerWorldScale) : 1f;

            Vector3 spawnCenter = cam.position + cam.forward * (1.1f * scale) + Vector3.down * (0.15f * scale);
            transform.position = spawnCenter + centerToPivotOffset;
            gameObject.SetActive(true);
            BeginCarry(interactor);
        }

        public void RestoreFromCheckpoint(Vector3 savedPos, Quaternion savedRot, bool savedActive)
        {
            isCarried = false;
            isHeavyDragging = false;
            isThrown = false;
            holderCamera = null;
            currentInteractor = null;
            if (AudioManager.HasInstance) AudioManager.Instance.SetHeavyDragLoop(false, savedPos);

            ChemicalBreak cb = GetComponent<ChemicalBreak>();
            if (cb != null) cb.ResetForCheckpoint();

            transform.SetPositionAndRotation(savedPos, savedRot);
            gameObject.SetActive(savedActive);
            SetCollidersEnabled(savedActive);
        }

        public void Interact(GameObject interactor)
        {
            if (!isCarried)
            {
                BeginCarry(interactor);
            }
            else
            {
                DropProp();
            }
        }

        private void BeginCarry(GameObject interactor)
        {
            currentInteractor = interactor;
            FirstPersonController fp = interactor != null ? interactor.GetComponent<FirstPersonController>() : null;
            holderCamera = (fp != null && fp.CameraRoot != null) ? fp.CameraRoot : (Camera.main != null ? Camera.main.transform : null);

            if (holderCamera == null)
            {
                return;
            }

            RefreshFloorFromHolder(force: true);

            float scale = GetWorldScale();
            Vector3 worldCenter = GetWorldCenter();
            centerToPivotOffset = transform.position - worldCenter;

            if (propRenderer != null)
            {
                Bounds b = propRenderer.bounds;
                propExtents = b.extents;
                horizontalRadius = Mathf.Max(0.15f * scale, Mathf.Max(propExtents.x, propExtents.z));
                bottomToPivotY = transform.position.y - b.min.y;
            }

            Vector2 camXZ = new Vector2(holderCamera.position.x, holderCamera.position.z);
            Vector2 objXZ = new Vector2(worldCenter.x, worldCenter.z);
            float currentHorizontalDist = Vector2.Distance(camXZ, objXZ);
            holdDistance = Mathf.Clamp(currentHorizontalDist, 0.9f * scale, 1.75f * scale);

            isThrown = false;
            SetCollidersEnabled(false);
            isCarried = true;
        }

        public void DropProp()
        {
            if (!isCarried && !isThrown)
            {
                return;
            }

            float scale = GetWorldScale();
            Vector3 currentCenter = GetWorldCenter();
            float checkTopY = holderCamera != null
                ? Mathf.Max(holderCamera.position.y, currentCenter.y + propExtents.y)
                : currentCenter.y + propExtents.y + (0.5f * scale);

            float surfaceY = FindHighestSupportSurfaceY(currentCenter.x, currentCenter.z, checkTopY, scale);

            Vector3 finalPos = transform.position;
            finalPos.y = surfaceY + bottomToPivotY;
            transform.position = finalPos;

            isCarried = false;
            isHeavyDragging = false;
            isThrown = false;
            if (AudioManager.HasInstance) AudioManager.Instance.SetHeavyDragLoop(false, transform.position);
            if (currentInteractor != null)
            {
                FirstPersonController fp = currentInteractor.GetComponent<FirstPersonController>();
                if (fp != null) fp.SetDraggingHeavyProp(false);
            }
            holderCamera = null;
            SetCollidersEnabled(true);
        }

        public void ThrowProp(Vector3 throwDirection)
        {
            if (!isCarried)
            {
                return;
            }

            float scale = GetWorldScale();
            isCarried = false;
            isThrown = true;
            throwTimer = 0f;

            Vector3 dir = throwDirection.sqrMagnitude > 0.001f ? throwDirection.normalized : Vector3.forward;
            throwVelocity = dir * (throwSpeed * scale) + Vector3.up * (1.8f * scale);
            holderCamera = null;
        }

        private void Update()
        {
            if (isCarried && holderCamera != null)
            {
                UpdateCarriedMovement();
                if (isHeavyDragging && AudioManager.HasInstance)
                {
                    AudioManager.Instance.SetHeavyDragLoop(true, transform.position);
                }
            }
            else if (isThrown)
            {
                UpdateThrownFlight();
            }
        }

        /// <summary>
        /// Mặt sàn dự phòng lấy theo chân người đang cầm, vì đồ vật có thể được mang sang tầng khác
        /// (trước đây giữ nguyên độ cao chỗ đặt ban đầu ở Tầng 1 nên ném ở Tầng hầm bị vỡ ngay trên tay).
        /// </summary>
        private void RefreshFloorFromHolder(bool force)
        {
            if (currentInteractor == null) return;

            CharacterController cc = currentInteractor.GetComponent<CharacterController>();
            if (cc == null || !cc.enabled)
            {
                if (force) defaultFloorY = currentInteractor.transform.position.y;
                return;
            }

            // Đang nhảy / rơi thì giữ mặt sàn cũ
            if (force || cc.isGrounded) defaultFloorY = cc.bounds.min.y;
        }

        private void UpdateCarriedMovement()
        {
            RefreshFloorFromHolder(force: false);

            float scale = GetWorldScale();

            // 1. Vị trí mong muốn theo hướng nhìn của Camera (nhìn lên sẽ nâng vật lên bàn/xe đẩy, nhìn xuống sẽ hạ thấp)
            Vector3 desiredCenter = holderCamera.position + holderCamera.forward * holdDistance + Vector3.down * (0.2f * scale);

            // 2. Chống xuyên tường / chướng ngại vật phía trước bằng SphereCast từ Camera tới vật
            Vector3 camToCenter = desiredCenter - holderCamera.position;
            float castDist = camToCenter.magnitude;
            if (castDist > 0.01f)
            {
                Vector3 castDir = camToCenter / castDist;
                int hitCount = Physics.SphereCastNonAlloc(
                    holderCamera.position,
                    horizontalRadius * 0.65f,
                    castDir,
                    castHits,
                    castDist,
                    ~0,
                    QueryTriggerInteraction.Ignore);

                float closestDist = castDist;
                RaycastHit closestHit = default;
                bool foundObstacle = false;

                for (int i = 0; i < hitCount; i++)
                {
                    Collider col = castHits[i].collider;
                    if (IsIgnoredCollider(col))
                    {
                        continue;
                    }

                    // Nếu va phải bàn/xe đẩy thấp hơn ngực người chơi -> cho phép nâng vật lên trên mặt bàn ở bước 3 thay vì chặn ngang
                    if (col.bounds.max.y <= holderCamera.position.y - (0.15f * scale))
                    {
                        continue;
                    }

                    if (castHits[i].distance < closestDist)
                    {
                        closestDist = castHits[i].distance;
                        closestHit = castHits[i];
                        foundObstacle = true;
                    }
                }

                if (foundObstacle)
                {
                    float safeDist = Mathf.Max(0.55f * scale, closestDist - (horizontalRadius * 0.4f));
                    desiredCenter = holderCamera.position + castDir * safeDist + closestHit.normal * (horizontalRadius * 0.3f);
                }
            }

            // 3. Chống xuyên mặt bàn / xe đẩy / mặt sàn: Tìm mặt phẳng cao nhất ngay dưới vật để đặt đáy vật nằm TRÊN mặt đó
            float checkTopY = Mathf.Max(holderCamera.position.y + (0.2f * scale), desiredCenter.y + propExtents.y);
            float supportSurfaceY = FindHighestSupportSurfaceY(desiredCenter.x, desiredCenter.z, checkTopY, scale);
            float minCenterY = supportSurfaceY + propExtents.y + (0.02f * scale);

            if (desiredCenter.y < minCenterY)
            {
                desiredCenter.y = minCenterY;
            }

            Vector3 targetPos = desiredCenter + centerToPivotOffset;
            transform.position = Vector3.Lerp(transform.position, targetPos, Time.deltaTime * followSpeed);
        }

        private void UpdateThrownFlight()
        {
            float scale = GetWorldScale();
            float dt = Time.deltaTime;
            throwTimer += dt;

            throwVelocity += Vector3.down * (throwGravity * scale * dt);
            Vector3 currentCenter = GetWorldCenter();
            Vector3 step = throwVelocity * dt;
            float stepDist = step.magnitude;

            // Kiểm tra va chạm với Quái vật hoặc Tường/Sàn trên đường bay
            if (stepDist > 0.0001f)
            {
                Vector3 dir = step / stepDist;
                int hitCount = Physics.SphereCastNonAlloc(
                    currentCenter,
                    horizontalRadius * 0.85f,
                    dir,
                    castHits,
                    stepDist + (0.15f * scale),
                    ~0,
                    QueryTriggerInteraction.Collide);

                for (int i = 0; i < hitCount; i++)
                {
                    Collider col = castHits[i].collider;
                    if (IsIgnoredCollider(col))
                    {
                        continue;
                    }

                    // Sprint 4: Ném trúng Trùm Subject Zero (hóa chất làm choáng 2s, lộ lõi)
                    SubjectZeroAI boss = col.GetComponentInParent<SubjectZeroAI>();
                    if (boss != null && !boss.IsDead)
                    {
                        boss.ReceiveHit(throwDamage, col);
                        if (GetComponent<ChemicalBreak>() != null && !boss.IsDead)
                        {
                            boss.ApplyStun(2f);
                        }
                        LandAfterThrow(currentCenter, scale);
                        return;
                    }

                    MonsterAI monster = col.GetComponentInParent<MonsterAI>();
                    if (monster != null && !monster.IsDead)
                    {
                        monster.TakeDamage(throwDamage);
                        // Chỉ hóa chất mới gây choáng
                        if (GetComponent<ChemicalBreak>() != null && !monster.IsDead)
                        {
                            monster.ApplyStun(2f);
                        }
                        LandAfterThrow(currentCenter, scale);
                        return;
                    }
                }

                // Kiểm tra chạm Tường / Bàn / Sàn vật lý
                for (int i = 0; i < hitCount; i++)
                {
                    Collider col = castHits[i].collider;
                    if (IsIgnoredCollider(col) || col.isTrigger)
                    {
                        continue;
                    }

                    Vector3 impactCenter = currentCenter + dir * Mathf.Max(0f, castHits[i].distance - horizontalRadius * 0.3f);
                    LandAfterThrow(impactCenter, scale);
                    return;
                }
            }

            // Quét thêm vùng lân cận đề phòng quái đang lao tới nhanh
            int nearbyCount = Physics.OverlapSphereNonAlloc(currentCenter, horizontalRadius * 1.15f, overlapHits, ~0, QueryTriggerInteraction.Collide);
            for (int i = 0; i < nearbyCount; i++)
            {
                Collider col = overlapHits[i];
                if (IsIgnoredCollider(col))
                {
                    continue;
                }

                // Sprint 4: Ném trúng Trùm Subject Zero (hóa chất làm choáng 2s, lộ lõi)
                SubjectZeroAI boss = col.GetComponentInParent<SubjectZeroAI>();
                if (boss != null && !boss.IsDead)
                {
                    boss.ReceiveHit(throwDamage, col);
                    if (GetComponent<ChemicalBreak>() != null && !boss.IsDead)
                    {
                        boss.ApplyStun(2f);
                    }
                    LandAfterThrow(currentCenter, scale);
                    return;
                }

                MonsterAI monster = col.GetComponentInParent<MonsterAI>();
                if (monster != null && !monster.IsDead)
                {
                    monster.TakeDamage(throwDamage);
                    // Chỉ hóa chất mới gây choáng
                    if (GetComponent<ChemicalBreak>() != null && !monster.IsDead)
                    {
                        monster.ApplyStun(2f);
                    }
                    LandAfterThrow(currentCenter, scale);
                    return;
                }
            }

            transform.position += step;

            // Chạm sàn đã được SphereCast ở trên xử lý; đây chỉ là chốt an toàn khi vật lọt xuống dưới sàn
            // (chừa 3m để ném từ bậc thang / chỗ cao xuống không bị vỡ giữa không trung)
            if (GetWorldCenter().y - propExtents.y <= defaultFloorY - (3f * scale) || throwTimer > 3.5f)
            {
                LandAfterThrow(GetWorldCenter(), scale);
            }
        }

        private void LandAfterThrow(Vector3 impactCenter, float scale)
        {
            isThrown = false;
            ChemicalBreak chemicalBreak = GetComponent<ChemicalBreak>();

            if (chemicalBreak != null)
            {
                chemicalBreak.Break(impactCenter);
                return;
            }
            float checkTopY = impactCenter.y + propExtents.y + (0.6f * scale);
            float surfaceY = FindHighestSupportSurfaceY(impactCenter.x, impactCenter.z, checkTopY, scale);

            Vector3 landedCenter = impactCenter;
            landedCenter.y = surfaceY + propExtents.y;
            transform.position = landedCenter + centerToPivotOffset;

            SetCollidersEnabled(true);

            // Phát tiếng va chạm kim loại / thủy tinh + thu hút quái vật khi đồ vật rơi xuống
            AudioManager.Instance.PlayPropMetalDrop(transform.position);
            GameEvents.RaiseNoiseEmitted(transform.position, 11f * scale);
        }

        private float FindHighestSupportSurfaceY(float worldX, float worldZ, float startTopY, float scale)
        {
            Vector3 rayOrigin = new Vector3(worldX, startTopY, worldZ);
            float maxRayDist = 3.5f * scale;
            int hitCount = Physics.RaycastNonAlloc(rayOrigin, Vector3.down, castHits, maxRayDist, ~0, QueryTriggerInteraction.Ignore);

            float highestY = defaultFloorY;
            bool foundSurface = false;

            for (int i = 0; i < hitCount; i++)
            {
                Collider col = castHits[i].collider;
                if (IsIgnoredCollider(col))
                {
                    continue;
                }

                // Chỉ nhận các bề mặt đỡ nằm ngang (mặt bàn, mặt xe đẩy, mặt giường, mặt sàn)
                if (castHits[i].normal.y < 0.45f)
                {
                    continue;
                }

                if (!foundSurface || castHits[i].point.y > highestY)
                {
                    highestY = castHits[i].point.y;
                    foundSurface = true;
                }
            }

            // Kiểm tra thêm bằng Bounds của các vật thể ngay bên dưới 
            Vector3 probeCenter = new Vector3(worldX, (startTopY + defaultFloorY) * 0.5f, worldZ);
            Vector3 probeHalfExtents = new Vector3(horizontalRadius * 0.55f, Mathf.Max(0.5f * scale, (startTopY - defaultFloorY) * 0.5f), horizontalRadius * 0.55f);
            int overlapCount = Physics.OverlapBoxNonAlloc(probeCenter, probeHalfExtents, overlapHits, Quaternion.identity, ~0, QueryTriggerInteraction.Ignore);

            for (int i = 0; i < overlapCount; i++)
            {
                Collider col = overlapHits[i];
                if (IsIgnoredCollider(col))
                {
                    continue;
                }

                float topY = col.bounds.max.y;
                // Nếu vật cản là mặt bàn / xe đẩy thấp hơn tầm mắt người chơi -> lấy đỉnh của nó làm mặt đỡ
                if (topY <= startTopY - (0.05f * scale) && topY > highestY)
                {
                    highestY = topY;
                }
            }

            return highestY;
        }

        private bool IsIgnoredCollider(Collider col)
        {
            if (col == null)
            {
                return true;
            }

            if (col.transform.IsChildOf(transform))
            {
                return true;
            }

            if (currentInteractor != null && col.transform.IsChildOf(currentInteractor.transform))
            {
                return true;
            }

            return false;
        }

        private float GetWorldScale()
        {
            if (currentInteractor != null)
            {
                return Mathf.Max(0.1f, currentInteractor.transform.localScale.y);
            }

            FirstPersonController fp = FindFirstObjectByType<FirstPersonController>();
            if (fp != null)
            {
                return Mathf.Max(0.1f, fp.PlayerWorldScale);
            }

            return 1f;
        }

        private void SetCollidersEnabled(bool enabledState)
        {
            if (propColliders != null)
            {
                for (int i = 0; i < propColliders.Length; i++)
                {
                    if (propColliders[i] != null)
                    {
                        propColliders[i].enabled = enabledState;
                    }
                }
            }

            if (propNavObstacle != null)
            {
                if (enabledState && navObstacleTransform != null)
                {
                    navObstacleTransform.position = GetWorldCenter();
                }
                propNavObstacle.enabled = enabledState;
            }
        }
    }
}
