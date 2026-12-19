using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using EvoDNA.Audio;
using EvoDNA.Player;
using EvoDNA.Systems;
using EvoDNA.UI;

namespace EvoDNA.Interaction
{
    public class ElevatorController : MonoBehaviour, IInteractable
    {
        private static readonly WaitForSeconds WaitSensorPoll = new WaitForSeconds(0.25f);
        private static readonly List<ElevatorController> ActiveElevators = new List<ElevatorController>();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticRegistry()
        {
            ActiveElevators.Clear();
        }

        [Header("Power Settings")]
        [SerializeField] private GeneratorController generator;

        [Header("Elevator Doors")]
        [SerializeField] private Transform leftDoor;
        [SerializeField] private Transform rightDoor;

        [Header("Door Settings")]
        [SerializeField] private float slideDistance = 0.8f;
        [SerializeField] private float doorDuration = 2f;
        [SerializeField] private float autoCloseDelay = 3f;

        private Coroutine autoCloseCoroutine;
        private Coroutine moveCoroutine;

        private Vector3 leftOpenPosition;
        private Vector3 rightOpenPosition;

        private Vector3 leftClosedPosition;
        private Vector3 rightClosedPosition;

        // Vùng cảm biến khung cửa (Light-curtain) chống kẹt CharacterController
        private Vector3 slideAxis;
        private Vector3 doorNormal;
        private Vector3 doorwayCenter;
        private float doorwayHalfWidth;
        private float doorwayHalfDepth;
        private float doorwayMinY;
        private float doorwayMaxY;
        private bool hasDoorwayBounds;

        private Collider[] leftDoorColliders;
        private Collider[] rightDoorColliders;
        private CharacterController cachedPlayerController;
        private float lastSensorNotifyTime = -10f;

        // Vùng cabin kín & NavMeshObstacle chặn quái không áp sát / thò đầu xuyên cửa thang máy
        private Transform registeredCabinPoint;
        private Vector3 cabinInwardDir;
        private bool hasCabinInwardDir;
        private GameObject elevatorNavObstacleObj;

        private bool isOpen;
        private bool isMoving;
        private bool isOpening;
        private bool isTravelForcedClose;

        public bool IsOpen => isOpen;
        public bool IsMoving => isMoving;
        public bool IsOpening => isOpening;
        public bool IsClosing => isMoving && !isOpening && !isTravelForcedClose;
        public bool IsSealedClosed => !isOpen && !(isMoving && isOpening);

        public bool HasPower =>
            generator != null && generator.PowerRestored;

        private void OnEnable()
        {
            if (!ActiveElevators.Contains(this))
            {
                ActiveElevators.Add(this);
            }
            GameEvents.OnPlayerRespawned += HandlePlayerRespawned;
        }

        private void OnDisable()
        {
            ActiveElevators.Remove(this);
            GameEvents.OnPlayerRespawned -= HandlePlayerRespawned;
        }

        // Hồi sinh tại checkpoint thang máy trong lúc cửa đang đóng -> tự mở cửa để người chơi không bị kẹt trong cabin
        private void HandlePlayerRespawned()
        {
            if (!isActiveAndEnabled) return;
            StartCoroutine(OpenDoorsAfterRespawnRoutine());
        }

        private IEnumerator OpenDoorsAfterRespawnRoutine()
        {
            yield return null;
            EnsureCachedPlayer();
            if (cachedPlayerController == null || !HasPower || isOpen || isMoving) yield break;
            if (ElevatorManager.IsAnyElevatorTravelling) yield break;
            if (!IsPointInsideCabin(cachedPlayerController.transform.position)) yield break;

            OpenDoors();
        }

        /// <summary>
        /// ElevatorManager đăng ký ArrivalPoint của tầng này để xác định chính xác hướng bên trong cabin.
        /// </summary>
        public void RegisterCabinPoint(Transform cabinArrivalPoint)
        {
            registeredCabinPoint = cabinArrivalPoint;
            UpdateCabinInwardDirection();
        }

        private void UpdateCabinInwardDirection()
        {
            if (!hasDoorwayBounds || registeredCabinPoint == null) return;

            Vector3 toCabin = registeredCabinPoint.position - doorwayCenter;
            toCabin.y = 0f;
            float dot = Vector3.Dot(toCabin, doorNormal);
            cabinInwardDir = dot >= 0f ? doorNormal : -doorNormal;
            hasCabinInwardDir = true;
        }

        /// <summary>
        /// Trả về true nếu người chơi đang ở trong thang máy đã đóng cửa hoặc đang di chuyển giữa các tầng.
        /// </summary>
        public static bool IsPlayerSafeInsideElevator(Vector3 playerPos)
        {
            if (ElevatorManager.IsAnyElevatorTravelling) return true;

            for (int i = 0; i < ActiveElevators.Count; i++)
            {
                ElevatorController elev = ActiveElevators[i];
                if (elev == null || !elev.hasDoorwayBounds) continue;
                if (!elev.IsSealedClosed) continue;

                if (elev.IsPointInsideCabin(playerPos))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Trả về true nếu một vị trí trên cùng tầng nằm quá gần khung cửa của bất kỳ thang máy nào.
        /// </summary>
        public static bool IsNearAnyElevatorDoor(Vector3 worldPos, float horizontalRadius)
        {
            float rSqr = horizontalRadius * horizontalRadius;
            for (int i = 0; i < ActiveElevators.Count; i++)
            {
                ElevatorController elev = ActiveElevators[i];
                if (elev == null || !elev.hasDoorwayBounds) continue;
                if (worldPos.y < elev.doorwayMinY - 1.2f || worldPos.y > elev.doorwayMaxY + 1.2f) continue;

                Vector3 diff = worldPos - elev.doorwayCenter;
                diff.y = 0f;
                if (diff.sqrMagnitude <= rSqr)
                {
                    return true;
                }
            }

            return false;
        }

        public bool IsPointInsideCabin(Vector3 worldPos)
        {
            if (!hasDoorwayBounds) return false;
            if (worldPos.y < doorwayMinY - 0.7f || worldPos.y > doorwayMaxY + 0.7f) return false;

            Vector3 delta = worldPos - doorwayCenter;
            float alongWidth = Mathf.Abs(Vector3.Dot(delta, slideAxis));
            if (alongWidth > doorwayHalfWidth + 2.2f) return false;

            if (hasCabinInwardDir)
            {
                float depthIn = Vector3.Dot(delta, cabinInwardDir);
                return depthIn >= -0.15f && depthIn <= 4.8f;
            }

            // Dự phòng nếu chưa có ArrivalPoint: kiểm tra khoảng cách sát cabin sau khung cửa
            float absDepth = Mathf.Abs(Vector3.Dot(delta, doorNormal));
            return absDepth <= 3.6f;
        }

        private bool isGeometryInitialized;

        private void Awake()
        {
            InitializeDoorGeometryIfNeeded();
        }

        private void Start()
        {
            InitializeDoorGeometryIfNeeded();
            if (!isGeometryInitialized) return;

            UpdateCabinInwardDirection();
            CreateElevatorNavMeshObstacle();

            // Lắng nghe sự kiện khôi phục nguồn điện.
            if (generator != null)
            {
                generator.OnPowerRestored += HandlePowerRestored;

                if (generator.PowerRestored)
                    HandlePowerRestored();
            }
        }

        private void InitializeDoorGeometryIfNeeded()
        {
            if (isGeometryInitialized) return;

            if (leftDoor == null || rightDoor == null)
            {
                Debug.LogWarning("[Elevator] Chưa gán cửa.");
                return;
            }

            // Lưu vị trí mở cửa ban đầu.
            leftOpenPosition = leftDoor.position;
            rightOpenPosition = rightDoor.position;

            // Xác định hướng trượt giữa hai cánh cửa.
            Vector3 direction =
                (rightOpenPosition - leftOpenPosition).normalized;

            // Tính vị trí đóng cửa.
            leftClosedPosition =
                leftOpenPosition + direction * slideDistance;

            rightClosedPosition =
                rightOpenPosition - direction * slideDistance;

            CacheDoorwaySensorGeometry();
            UpdateCabinInwardDirection();
            isOpen = true;
            isGeometryInitialized = true;
        }

        private void CacheDoorwaySensorGeometry()
        {
            leftDoorColliders = leftDoor.GetComponentsInChildren<Collider>(true);
            rightDoorColliders = rightDoor.GetComponentsInChildren<Collider>(true);
            AttachDoorInteractProxies(leftDoorColliders);
            AttachDoorInteractProxies(rightDoorColliders);

            Vector3 flatDir = rightOpenPosition - leftOpenPosition;
            flatDir.y = 0f;
            slideAxis = flatDir.sqrMagnitude > 0.0001f ? flatDir.normalized : transform.right;
            doorNormal = Vector3.Cross(Vector3.up, slideAxis).normalized;

            bool hasLeft = TryGetDoorBounds(leftDoor, leftDoorColliders, out Bounds leftBounds);
            bool hasRight = TryGetDoorBounds(rightDoor, rightDoorColliders, out Bounds rightBounds);

            if (hasLeft && hasRight)
            {
                Vector3 leftOffset = leftBounds.center - leftOpenPosition;
                Vector3 rightOffset = rightBounds.center - rightOpenPosition;
                Vector3 leftClosedCenter = leftClosedPosition + leftOffset;
                Vector3 rightClosedCenter = rightClosedPosition + rightOffset;

                doorwayCenter = (leftClosedCenter + rightClosedCenter) * 0.5f;
                doorwayMinY = Mathf.Min(leftBounds.min.y, rightBounds.min.y);
                doorwayMaxY = Mathf.Max(leftBounds.max.y, rightBounds.max.y);

                float leftHalfW = ProjectExtents(leftBounds.extents, slideAxis);
                float rightHalfW = ProjectExtents(rightBounds.extents, slideAxis);
                float centerHalfGap = Mathf.Abs(Vector3.Dot(rightClosedCenter - leftClosedCenter, slideAxis)) * 0.5f;
                doorwayHalfWidth = Mathf.Max(slideDistance, centerHalfGap + Mathf.Max(leftHalfW, rightHalfW));

                float halfThickness = Mathf.Max(
                    ProjectExtents(leftBounds.extents, doorNormal),
                    ProjectExtents(rightBounds.extents, doorNormal));
                doorwayHalfDepth = Mathf.Max(0.18f, halfThickness + 0.16f);
            }
            else
            {
                doorwayCenter = (leftClosedPosition + rightClosedPosition) * 0.5f;
                doorwayMinY = doorwayCenter.y - 0.5f;
                doorwayMaxY = doorwayCenter.y + 2.4f;
                doorwayHalfWidth = Mathf.Max(0.8f, slideDistance);
                doorwayHalfDepth = 0.45f;
            }

            hasDoorwayBounds = true;
        }

        private static bool TryGetDoorBounds(Transform doorRoot, Collider[] colliders, out Bounds combined)
        {
            combined = default;
            bool initialized = false;

            if (colliders != null)
            {
                for (int i = 0; i < colliders.Length; i++)
                {
                    Collider col = colliders[i];
                    if (col == null || !col.enabled || col.isTrigger) continue;

                    if (!initialized)
                    {
                        combined = col.bounds;
                        initialized = true;
                    }
                    else
                    {
                        combined.Encapsulate(col.bounds);
                    }
                }
            }

            if (initialized) return true;

            Renderer[] renderers = doorRoot.GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                Renderer rend = renderers[i];
                if (rend == null) continue;

                if (!initialized)
                {
                    combined = rend.bounds;
                    initialized = true;
                }
                else
                {
                    combined.Encapsulate(rend.bounds);
                }
            }

            return initialized;
        }

        private static float ProjectExtents(Vector3 extents, Vector3 axis)
        {
            return Mathf.Abs(extents.x * axis.x) +
                   Mathf.Abs(extents.y * axis.y) +
                   Mathf.Abs(extents.z * axis.z);
        }

        // Cho phép nhìn thẳng vào cánh cửa (cả trong cabin lẫn ngoài hành lang) và bấm [E] để mở cửa
        private void AttachDoorInteractProxies(Collider[] colliders)
        {
            if (colliders == null) return;
            for (int i = 0; i < colliders.Length; i++)
            {
                Collider col = colliders[i];
                if (col == null || col.isTrigger) continue;
                if (col.GetComponentInParent<IInteractable>() != null) continue;

                ElevatorDoorInteract proxy = col.gameObject.AddComponent<ElevatorDoorInteract>();
                proxy.Bind(this);
            }
        }

        private void EnsureCachedPlayer()
        {
            if (cachedPlayerController != null) return;

            FirstPersonController fpc = FindFirstObjectByType<FirstPersonController>();
            if (fpc != null)
            {
                cachedPlayerController = fpc.GetComponent<CharacterController>();
            }
        }

        /// <summary>
        /// Kiểm tra người chơi có đang đứng chắn trong khung cửa thang máy hay chạm vùng trượt cánh cửa không.
        /// </summary>
        public bool IsPlayerInDoorway()
        {
            if (!hasDoorwayBounds) return false;

            EnsureCachedPlayer();
            if (cachedPlayerController == null || !cachedPlayerController.enabled) return false;

            Transform pt = cachedPlayerController.transform;
            Vector3 playerCenter = pt.TransformPoint(cachedPlayerController.center);
            float horizontalScale = Mathf.Max(Mathf.Abs(pt.lossyScale.x), Mathf.Abs(pt.lossyScale.z));
            float playerRadius = Mathf.Max(0.25f, cachedPlayerController.radius * horizontalScale);
            float playerHalfHeight = Mathf.Max(0.45f, cachedPlayerController.height * 0.5f * Mathf.Abs(pt.lossyScale.y));

            // Giới hạn nghiêm theo trục Y để người chơi ở tầng khác trong cùng giếng thang không kích hoạt nhầm
            float playerMinY = playerCenter.y - playerHalfHeight;
            float playerMaxY = playerCenter.y + playerHalfHeight;
            if (playerMaxY < doorwayMinY - 0.25f || playerMinY > doorwayMaxY + 0.25f) return false;

            Vector3 delta = playerCenter - doorwayCenter;
            float alongWidth = Mathf.Abs(Vector3.Dot(delta, slideAxis));
            float alongDepth = Mathf.Abs(Vector3.Dot(delta, doorNormal));

            if (alongWidth <= doorwayHalfWidth + 0.05f &&
                alongDepth <= doorwayHalfDepth + playerRadius * 0.85f)
            {
                return true;
            }

            float padSqr = (playerRadius + 0.12f) * (playerRadius + 0.12f);
            if (IsPointNearDoorColliders(playerCenter, padSqr, leftDoorColliders) ||
                IsPointNearDoorColliders(playerCenter, padSqr, rightDoorColliders))
            {
                return true;
            }

            return false;
        }

        private static bool IsPointNearDoorColliders(Vector3 point, float maxDistSqr, Collider[] colliders)
        {
            if (colliders == null) return false;

            for (int i = 0; i < colliders.Length; i++)
            {
                Collider col = colliders[i];
                if (col == null || !col.enabled || col.isTrigger) continue;

                if (col.bounds.SqrDistance(point) <= maxDistSqr)
                {
                    return true;
                }
            }

            return false;
        }

        // Tự động đóng cửa khi máy phát cấp điện.
        private void HandlePowerRestored()
        {
            CloseDoors(forceClose: false);
        }

        private void CreateElevatorNavMeshObstacle()
        {
            if (!hasDoorwayBounds || elevatorNavObstacleObj != null) return;

            // Khoét vùng NavMesh quanh cửa & cabin thang máy để quái KHÔNG đi vào cabin hay ép mặt xuyên cửa thép.
            // Lưu ý: NavMeshObstacle chỉ chặn AI (NavMeshAgent), KHÔNG cản CharacterController của người chơi.
            elevatorNavObstacleObj = new GameObject($"ElevatorNavObstacle_{gameObject.name}");
            Quaternion rot = Quaternion.LookRotation(doorNormal, Vector3.up);
            float height = Mathf.Max(2.8f, (doorwayMaxY - doorwayMinY) + 0.4f);
            Vector3 obsCenter = new Vector3(doorwayCenter.x, doorwayMinY + height * 0.5f, doorwayCenter.z);

            elevatorNavObstacleObj.transform.SetPositionAndRotation(obsCenter, rot);
            elevatorNavObstacleObj.transform.localScale = Vector3.one;

            NavMeshObstacle obs = elevatorNavObstacleObj.AddComponent<NavMeshObstacle>();
            obs.shape = NavMeshObstacleShape.Box;
            obs.center = Vector3.zero;
            obs.size = new Vector3(
                Mathf.Max(2.6f, doorwayHalfWidth * 2f + 1.1f),
                height,
                1.75f
            );
            obs.carving = true;
            obs.carveOnlyStationary = true;
            obs.enabled = true;
        }

        // Hủy đăng ký sự kiện khi đối tượng bị hủy.
        private void OnDestroy()
        {
            ActiveElevators.Remove(this);
            if (generator != null)
                generator.OnPowerRestored -= HandlePowerRestored;
            if (elevatorNavObstacleObj != null)
                Destroy(elevatorNavObstacleObj);
        }

        public string GetInteractPrompt()
        {
            if (!HasPower)
                return "Thang máy chưa có điện";

            if (IsClosing)
                return "[E] Mở lại cửa thang máy";

            if (isMoving)
                return "Thang máy đang hoạt động...";

            if (isOpen) return "[E] Giữ cửa mở";

            return "[E] Gọi thang máy";
        }

        public void Interact(GameObject interactor)
        {
            if (!HasPower)
            {
                AudioManager.Instance.PlayDoorLocked(transform.position);
                if (GameHUDManager.HasInstance)
                {
                    GameHUDManager.Instance.ShowNotification("Thang máy chưa có điện! Hãy khởi động máy phát điện ở Tầng hầm.", 2.6f);
                }
                return;
            }

            // Cho phép bấm [E] đảo chiều mở lại ngay khi cửa đang đóng tự động
            if (isMoving && !IsClosing) return;

            OpenDoors();
        }

        // Tự động đóng cửa sau một khoảng thời gian (có cảm biến chờ người bước ra khỏi khung cửa).
        private IEnumerator AutoCloseRoutine()
        {
            yield return new WaitForSeconds(autoCloseDelay);

            while (HasPower && isOpen && !isMoving && IsPlayerInDoorway())
            {
                yield return WaitSensorPoll;
            }

            autoCloseCoroutine = null;

            if (HasPower && isOpen && !isMoving)
                CloseDoors(forceClose: false);
        }

        // Hủy thời gian chờ tự động đóng cửa.
        private void CancelAutoClose()
        {
            if (autoCloseCoroutine == null) return;

            StopCoroutine(autoCloseCoroutine);
            autoCloseCoroutine = null;
        }

        // Mở cửa thang máy.
        public void OpenDoors()
        {
            if (!HasPower || leftDoor == null || rightDoor == null) return;

            if (isMoving)
            {
                // Nếu đang đóng bình thường (không phải đóng cưỡng bức lúc chuyển tầng) -> đảo chiều mở lại ngay
                if (IsClosing)
                {
                    CancelAutoClose();
                    StartDoorMove(opening: true, forceClose: false);
                }
                return;
            }

            CancelAutoClose();

            // Nếu cửa đang mở, bắt đầu lại thời gian chờ.
            if (isOpen)
            {
                autoCloseCoroutine = StartCoroutine(AutoCloseRoutine());
                return;
            }

            StartDoorMove(opening: true, forceClose: false);
        }

        // Đóng cửa thang máy.
        public void CloseDoors(bool forceClose = false)
        {
            if (leftDoor == null || rightDoor == null) return;

            if (forceClose)
            {
                CancelAutoClose();
                if (!isOpen && !isMoving) return;
                StartDoorMove(opening: false, forceClose: true);
                return;
            }

            if (isMoving || !isOpen) return;

            CancelAutoClose();
            if (IsPlayerInDoorway())
            {
                autoCloseCoroutine = StartCoroutine(AutoCloseRoutine());
                return;
            }

            StartDoorMove(opening: false, forceClose: false);
        }

        private void StartDoorMove(bool opening, bool forceClose)
        {
            if (moveCoroutine != null)
            {
                StopCoroutine(moveCoroutine);
                moveCoroutine = null;
            }

            isOpening = opening;
            isTravelForcedClose = !opening && forceClose;
            moveCoroutine = StartCoroutine(MoveDoors(opening, forceClose));
        }

        // Điều khiển chuyển động hai cánh cửa (kèm cảm biến chống kẹt).
        private IEnumerator MoveDoors(bool opening, bool forceClose)
        {
            isMoving = true;
            AudioManager.Instance.PlayDoorToggle(transform.position, isSliding: true, opening);

            Vector3 leftStart = leftDoor.position;
            Vector3 rightStart = rightDoor.position;

            Vector3 leftTarget = opening
                ? leftOpenPosition
                : leftClosedPosition;

            Vector3 rightTarget = opening
                ? rightOpenPosition
                : rightClosedPosition;

            float fullDist = Vector3.Distance(leftOpenPosition, leftClosedPosition);
            float remainingDist = Vector3.Distance(leftStart, leftTarget);
            float ratio = fullDist > 0.001f ? Mathf.Clamp01(remainingDist / fullDist) : 1f;
            float duration = Mathf.Max(0.15f, doorDuration * ratio);
            float elapsed = 0f;

            while (elapsed < duration)
            {
                // Cảm biến an toàn: người chơi đứng giữa cửa đang đóng -> dừng đóng và tự trượt mở lại ngay
                if (!opening && !forceClose && IsPlayerInDoorway())
                {
                    if (GameHUDManager.HasInstance && Time.time - lastSensorNotifyTime >= 2.0f)
                    {
                        lastSensorNotifyTime = Time.time;
                        GameHUDManager.Instance.ShowNotification("Cảm biến cửa thang máy: Phát hiện người ở khung cửa, đang mở lại!", 1.8f);
                    }

                    moveCoroutine = null;
                    StartDoorMove(opening: true, forceClose: false);
                    yield break;
                }

                elapsed += Time.deltaTime;
                float t = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(elapsed / duration));

                leftDoor.position = Vector3.Lerp(leftStart, leftTarget, t);
                rightDoor.position = Vector3.Lerp(rightStart, rightTarget, t);

                yield return null;
            }

            leftDoor.position = leftTarget;
            rightDoor.position = rightTarget;

            isOpen = opening;
            isMoving = false;
            isTravelForcedClose = false;
            moveCoroutine = null;

            // Bắt đầu đếm thời gian sau khi cửa mở hoàn toàn.
            if (opening && HasPower)
            {
                CancelAutoClose();
                autoCloseCoroutine = StartCoroutine(AutoCloseRoutine());
            }
        }
    }
}