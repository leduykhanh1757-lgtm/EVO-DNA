using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;
using EvoDNA.Audio;
using EvoDNA.Player;
using EvoDNA.Systems;
using EvoDNA.UI;

namespace EvoDNA.Interaction
{
    public enum DoorType
    {
        Normal = 0,   // Cửa thường: Đến gần hiện "F : Mở", bấm F để mở/đóng
        Passcode = 1, // Cửa mật mã: Hiện Popup nhập mật mã, nhập đúng thì mở
        Keycard = 2   // Cửa thẻ từ: Cần nhặt Thẻ Từ Ra Vào mới mở được
    }

    public enum DoorMotionMode
    {
        RotateHinge = 0, // Cửa quay bản lề 90 độ
        SlideSide = 1,   // Cửa trượt ngang sang trái / phải
        SlideUp = 2      // Cửa trượt thẳng lên trên
    }

    public class DoorController : MonoBehaviour
    {
        public static DoorController ActiveTriggerDoor { get; private set; }
        public static bool IsPasscodePopupOpen { get; private set; }
        public static bool IsAnyDoorCapturingInput => ActiveTriggerDoor != null || IsPasscodePopupOpen || CircuitPuzzleUI.IsPuzzleOpen;
        public static bool IsElectricPowerUnlocked { get; private set; }
        public static bool IsServerRoomLockdownLifted { get; private set; }
        private static int lastDoorInteractFrame = -1;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            ClearStaticFlags();

            // Biến static không tự về mặc định khi tải lại Scene (Về Menu / Chơi mới),
            // nên xóa lại mỗi lần Scene được tải; tải khe lưu sẽ gán lại sau đó.
            UnityEngine.SceneManagement.SceneManager.sceneLoaded -= HandleSceneLoaded;
            UnityEngine.SceneManagement.SceneManager.sceneLoaded += HandleSceneLoaded;
        }

        private static void HandleSceneLoaded(UnityEngine.SceneManagement.Scene scene, UnityEngine.SceneManagement.LoadSceneMode mode)
        {
            if (mode == UnityEngine.SceneManagement.LoadSceneMode.Single)
            {
                ClearStaticFlags();
            }
        }

        private static void ClearStaticFlags()
        {
            ActiveTriggerDoor = null;
            IsPasscodePopupOpen = false;
            IsElectricPowerUnlocked = false;
            IsServerRoomLockdownLifted = false;
            lastDoorInteractFrame = -1;
        }

        public static void SetElectricPowerUnlocked(bool unlocked)
        {
            IsElectricPowerUnlocked = unlocked;
            if (ActiveTriggerDoor != null)
            {
                ActiveTriggerDoor.RefreshDoorPromptUI();
            }
        }

        public static void SetServerRoomLockdownLifted(bool lifted)
        {
            IsServerRoomLockdownLifted = lifted;
            if (ActiveTriggerDoor != null)
            {
                ActiveTriggerDoor.RefreshDoorPromptUI();
            }
        }

        [Header("1. Phân loại Cửa")]
        [SerializeField] private DoorType doorType = DoorType.Normal;
        [SerializeField] private DoorMotionMode motionMode = DoorMotionMode.RotateHinge;
        [SerializeField] private string doorTitle = "Cửa Phòng Lab";

        [Header("2. Cửa Quay 90 độ (RotateHinge)")]
        [Tooltip("Kéo GameObject 'hinge' vào đây (để 'hinge' làm con bên trong cửa).")]
        [SerializeField] private Transform hingePivot;
        [Tooltip("Tích chọn để đổi trục bản lề sang mép đối diện (Trái <-> Phải)")]
        [SerializeField] private bool flipHingeEdge = false;
        [Tooltip("Góc mở cửa (90 hoặc -90 để đổi hướng mở vào trong / ra ngoài)")]
        [SerializeField] private float openAngle = 90f;
        [SerializeField] private float rotateSpeed = 160f;

        [Header("3. Cửa Trượt Ngang / Lên (SlideSide / SlideUp)")]
        [Tooltip("1 = Trượt sang Phải (hoặc Lên), -1 = Trượt sang Trái")]
        [SerializeField] private float slideDirectionSign = 1f;
        [Tooltip("Tỉ lệ quãng đường trượt so với chiều rộng cánh cửa (0.92 = trượt gọn hết khung cửa)")]
        [SerializeField] private float slideWidthRatio = 0.92f;
        [SerializeField] private float slideSpeed = 2.6f;
        [Tooltip("Cánh cửa ghép đôi (VD: Door_left <-> Door_right) để bấm F mở đồng thời cả 2 cánh tách sang 2 bên")]
        [SerializeField] private DoorController pairedDoor;
        [Tooltip("Các phụ kiện rời (tay nắm cửa, ổ khóa, kính...) sẽ tự động quay/trượt đồng bộ theo cánh cửa này")]
        [SerializeField] private Transform[] attachedParts;

        [Header("4. Cài đặt Mật mã / Thẻ từ / Nguồn điện Cầu Chì / Phong Tỏa Server")]
        [SerializeField] private string correctPasscode = "97805";
        [SerializeField] private float wrongPasscodeAlarmRadius = 15f;
        [SerializeField] private string unlockCheckpointLabel = "CP1 - Thoát Phòng Khởi Đầu (97805)";
        [SerializeField] private bool triggersStartRoomQuest = true;
        [SerializeField] private bool triggersDirectorOfficeQuest = false;
        [SerializeField] private bool autoPopupOnTriggerEnter = true;
        [SerializeField] private string requiredKeycardId = "keycard_lab";
        [SerializeField] private string requiredKeycardName = "Thẻ Từ Ra Vào";
        [Tooltip("Bật cho các cửa electric_door: Phải phá/sửa Hộp Cầu Chì Tầng 1 thì cửa điện mới hoạt động")]
        [SerializeField] private bool requiresFusePower = false;
        [Tooltip("Bật cho cửa Phòng Server Tầng 2 (CĐ6): Phải bấm nút Gỡ Phong Tỏa trong Phòng Giám Đốc mới mở được")]
        [SerializeField] private bool requiresServerLockdownLift = false;

        // Runtime cached geometry (scale-safe 1x & 20x)
        private Vector3 closedWorldPos;
        private Vector3 hingeWorldPos;
        private Vector3[] attachedClosedPositions;
        private Quaternion[] attachedClosedRotations;
        private Vector3 closedCenterOffsetFromHinge;
        private Vector3 initialBladeDir = Vector3.forward;
        private Vector3 slideWorldAxis = Vector3.right;
        private float slideWorldDistance = 1.0f;
        private float doorWidth = 1.0f;
        private float doorThickness = 0.12f;
        private float doorHeight = 2.1f;

        private NavMeshObstacle doorNavObstacle;
        private Transform navObstacleTransform;
        private GameObject runtimeTriggerZoneObj;
        private readonly Collider[] overlapHits = new Collider[16];
        private float lastBlockedNotifyTime;

        private bool isOpen;
        private bool isUnlocked;
        private bool isPlayerInsideTrigger;
        private bool isShowingPopup;
        private bool isBlockedStopped;
        private float currentAngle;
        private float currentSlideProgress; // 0 = đóng, 1 = mở hết
        private int wrongPasscodeAttempts;
        private float keypadLockoutEndTime;

        private string enteredInput = string.Empty;
        private FirstPersonController cachedPlayer;

        public DoorMotionMode MotionMode => motionMode;
        public float SlideDirectionSign => slideDirectionSign;
        public float OpenAngle => openAngle;
        public bool FlipHingeEdge => flipHingeEdge;
        public DoorController PairedDoor => pairedDoor;

        public void ToggleFlipHingeEdge()
        {
            flipHingeEdge = !flipHingeEdge;
            openAngle = -openAngle;
        }

        public void SetPairedDoor(DoorController partner)
        {
            pairedDoor = partner;
        }

        public void SetAttachedParts(Transform[] parts)
        {
            attachedParts = parts;
        }

        public bool IsOpen => isOpen;
        public bool IsUnlocked => isUnlocked;
        public bool IsLockedForMonster =>
            (requiresFusePower && !IsElectricPowerUnlocked) ||
            (requiresServerLockdownLift && !IsServerRoomLockdownLifted) ||
            (doorType != DoorType.Normal && !isUnlocked);

        public void RestoreFromCheckpoint(bool savedOpen, bool savedUnlocked)
        {
            if (isShowingPopup)
            {
                ClosePasscodePopup();
            }

            wrongPasscodeAttempts = 0;
            keypadLockoutEndTime = 0f;
            isBlockedStopped = false;
            isUnlocked = savedUnlocked;
            isOpen = savedOpen;

            if (motionMode == DoorMotionMode.RotateHinge)
            {
                float targetAngle = savedOpen ? openAngle : 0f;
                float delta = targetAngle - currentAngle;
                if (!Mathf.Approximately(delta, 0f))
                {
                    currentAngle = targetAngle;
                    transform.RotateAround(hingeWorldPos, Vector3.up, delta);
                    SyncAttachedPartsRotate();
                }
            }
            else
            {
                currentSlideProgress = savedOpen ? 1f : 0f;
                Vector3 offset = slideWorldAxis * (slideDirectionSign * slideWorldDistance * currentSlideProgress);
                transform.position = closedWorldPos + offset;
                SyncAttachedPartsSlide(offset);
            }

            UpdateNavObstacleTransform();
            UpdateNavMeshObstacleState();

            if (isPlayerInsideTrigger)
            {
                RefreshDoorPromptUI();
            }
        }

        /// <summary>
        /// GDD Bảng 8.12: Quái thường mở được cửa thường nhưng KHÔNG mở được cửa khóa.
        /// </summary>
        public bool TryOpenByMonster()
        {
            if (IsLockedForMonster) return false;
            if (isOpen) return true;

            isBlockedStopped = false;
            isOpen = true;
            if (pairedDoor != null)
            {
                pairedDoor.SyncOpenStateFromPartner(true, isUnlocked);
            }
            if (isPlayerInsideTrigger)
            {
                RefreshDoorPromptUI();
            }
            return true;
        }

        public void SyncOpenStateFromPartner(bool openState, bool unlockedState)
        {
            isUnlocked = unlockedState;
            isBlockedStopped = false;
            isOpen = openState;
        }

        public void ConfigureDoor(
            DoorType type,
            string title,
            Transform hinge,
            float angle = 90f,
            string code = "97805",
            DoorMotionMode mode = DoorMotionMode.RotateHinge,
            float slideSign = 1f,
            bool requireFuse = false)
        {
            doorType = type;
            doorTitle = title;
            hingePivot = hinge;
            openAngle = angle;
            correctPasscode = code;
            motionMode = mode;
            slideDirectionSign = slideSign >= 0f ? 1f : -1f;
            requiresFusePower = requireFuse;
        }

        public void SetRequiresFusePower(bool requireFuse)
        {
            requiresFusePower = requireFuse;
        }

        public void ConfigureSprint3PasscodeDoor(string title, string code, float alarmRadius, string cpLabel, bool isDirectorDoor)
        {
            doorType = DoorType.Passcode;
            doorTitle = title;
            correctPasscode = code;
            wrongPasscodeAlarmRadius = alarmRadius;
            unlockCheckpointLabel = cpLabel;
            triggersStartRoomQuest = !isDirectorDoor;
            triggersDirectorOfficeQuest = isDirectorDoor;
            requiresServerLockdownLift = false;
            autoPopupOnTriggerEnter = false;
        }

        public void ConfigureServerLockdownDoor(string title = "Cửa Phòng Server (Phong Tỏa)")
        {
            doorType = DoorType.Normal;
            doorTitle = title;
            requiresServerLockdownLift = true;
            requiresFusePower = false;
        }

        public void ConfigureKeycardDoor(
            string title,
            Transform hinge,
            DoorMotionMode mode = DoorMotionMode.SlideSide,
            float angle = 90f,
            float slideSign = 1f,
            string keycardId = "keycard_lab",
            string keycardDisplay = "Thẻ Từ Ra Vào")
        {
            doorType = DoorType.Keycard;
            doorTitle = title;
            hingePivot = hinge;
            motionMode = mode;
            openAngle = angle;
            slideDirectionSign = slideSign >= 0f ? 1f : -1f;
            requiredKeycardId = keycardId;
            requiredKeycardName = keycardDisplay;
        }

        private void Awake()
        {
            if (IsNonRoomDoor(gameObject))
            {
                BoxCollider[] boxes = GetComponents<BoxCollider>();
                for (int i = 0; i < boxes.Length; i++)
                {
                    if (boxes[i] != null && boxes[i].isTrigger)
                    {
                        Destroy(boxes[i]);
                    }
                }
                Destroy(this);
                return;
            }

            closedWorldPos = transform.position;
            ApplyFloor2RuntimeAutoCorrections();
            ComputeDoorGeometry();
            EnsureDoorTriggerZone();
            CacheAttachedPartsInitialPose();
            CreateDoorNavMeshObstacle();
            isUnlocked = (doorType == DoorType.Normal);
        }

        private void ApplyFloor2RuntimeAutoCorrections()
        {
            // Sửa tự động trường hợp Cửa Phòng Server (Object_4.007) bị gắn nhầm thành Cửa Phòng Lab thường do bản Scene cũ gắn nhầm lên node gốc Demo_moitruong_0212
            if (gameObject.name == "Object_4.007" && !requiresServerLockdownLift && doorType == DoorType.Normal)
            {
                ConfigureServerLockdownDoor("Cửa Phòng Server (Phong Tỏa)");
            }
            else if (gameObject.name == "Plane.001_Door_0" && doorType == DoorType.Normal && doorTitle == "Cửa Phòng Lab")
            {
                doorTitle = "Cửa Phòng An Ninh";
            }
        }

        private void EnsureDoorTriggerZone()
        {
            // Vô hiệu hóa các BoxCollider trigger gắn trực tiếp lên cánh cửa quay/trượt (dễ bị lệch trục hoặc xoay mất vùng bấm [E] khi mở cửa)
            BoxCollider[] boxes = GetComponents<BoxCollider>();
            for (int i = 0; i < boxes.Length; i++)
            {
                if (boxes[i] != null && boxes[i].isTrigger)
                {
                    boxes[i].enabled = false;
                }
            }

            Vector3 doorwayCenter = hingeWorldPos + closedCenterOffsetFromHinge;
            Quaternion doorwayRot = Quaternion.LookRotation(initialBladeDir, Vector3.up);

            runtimeTriggerZoneObj = new GameObject($"DoorTriggerZone_{gameObject.name}");
            runtimeTriggerZoneObj.transform.SetPositionAndRotation(doorwayCenter, doorwayRot);
            runtimeTriggerZoneObj.transform.localScale = Vector3.one;

            BoxCollider trigger = runtimeTriggerZoneObj.AddComponent<BoxCollider>();
            trigger.isTrigger = true;
            trigger.center = Vector3.zero;
            trigger.size = new Vector3(
                Mathf.Max(1.85f, doorThickness + 1.75f),
                Mathf.Max(2.0f, doorHeight + 0.15f),
                Mathf.Max(0.95f, doorWidth + 0.35f)
            );

            DoorTriggerRelay relay = runtimeTriggerZoneObj.AddComponent<DoorTriggerRelay>();
            relay.Initialize(this);
        }

        internal void HandleRelayTriggerEnter(Collider other)
        {
            OnTriggerEnter(other);
        }

        internal void HandleRelayTriggerExit(Collider other)
        {
            OnTriggerExit(other);
        }

        private void CacheAttachedPartsInitialPose()
        {
            if (attachedParts == null || attachedParts.Length == 0) return;

            attachedClosedPositions = new Vector3[attachedParts.Length];
            attachedClosedRotations = new Quaternion[attachedParts.Length];
            for (int i = 0; i < attachedParts.Length; i++)
            {
                if (attachedParts[i] == null) continue;
                attachedClosedPositions[i] = attachedParts[i].position;
                attachedClosedRotations[i] = attachedParts[i].rotation;
            }
        }

        private void SyncAttachedPartsRotate()
        {
            if (attachedParts == null || attachedClosedPositions == null) return;

            Quaternion rot = Quaternion.Euler(0f, currentAngle, 0f);
            for (int i = 0; i < attachedParts.Length; i++)
            {
                Transform part = attachedParts[i];
                if (part == null || part.IsChildOf(transform)) continue;

                Vector3 offsetFromHinge = attachedClosedPositions[i] - hingeWorldPos;
                part.SetPositionAndRotation(
                    hingeWorldPos + rot * offsetFromHinge,
                    rot * attachedClosedRotations[i]);
            }
        }

        private void SyncAttachedPartsSlide(Vector3 slideOffset)
        {
            if (attachedParts == null || attachedClosedPositions == null) return;

            for (int i = 0; i < attachedParts.Length; i++)
            {
                Transform part = attachedParts[i];
                if (part == null || part.IsChildOf(transform)) continue;

                part.position = attachedClosedPositions[i] + slideOffset;
            }
        }

        private void SanitizeDistantAttachedParts(Bounds doorBounds)
        {
            if (attachedParts == null || attachedParts.Length == 0) return;

            // Loại bỏ phụ kiện bị gán nhầm nằm cách cánh cửa quá 0.65m (tránh vật thể lạ bay theo cửa hoặc làm sai hướng bản lề)
            const float maxAttachDistSqr = 0.65f * 0.65f;
            for (int i = 0; i < attachedParts.Length; i++)
            {
                Transform part = attachedParts[i];
                if (part == null || part == transform || part.IsChildOf(transform))
                {
                    attachedParts[i] = null;
                    continue;
                }

                Renderer pr = part.GetComponentInChildren<Renderer>();
                Vector3 partCenter = pr != null ? pr.bounds.center : part.position;
                if (doorBounds.SqrDistance(partCenter) > maxAttachDistSqr)
                {
                    attachedParts[i] = null;
                }
            }
        }

        private void ComputeDoorGeometry()
        {
            if (hingePivot == null)
            {
                Transform childHinge = transform.Find("hinge");
                if (childHinge == null) childHinge = transform.Find("Hinge");
                hingePivot = childHinge != null ? childHinge : transform;
            }

            hingeWorldPos = hingePivot.position;
            Renderer rend = GetComponentInChildren<Renderer>();
            MeshFilter mf = GetComponentInChildren<MeshFilter>();

            // 1. Tính chính xác trục ngang rộng nhất của cánh cửa (miễn nhiễm với mọi kiểu xoay trục Blender X=-90/Y=-90/Z=180)
            Vector3 wideHorizontalVec = Vector3.zero;
            if (mf != null && mf.sharedMesh != null)
            {
                Vector3 localSz = mf.sharedMesh.bounds.size;
                Vector3 ax = mf.transform.TransformVector(new Vector3(localSz.x, 0f, 0f)); ax.y = 0f;
                Vector3 ay = mf.transform.TransformVector(new Vector3(0f, localSz.y, 0f)); ay.y = 0f;
                Vector3 az = mf.transform.TransformVector(new Vector3(0f, 0f, localSz.z)); az.y = 0f;

                wideHorizontalVec = ax;
                if (ay.sqrMagnitude > wideHorizontalVec.sqrMagnitude) wideHorizontalVec = ay;
                if (az.sqrMagnitude > wideHorizontalVec.sqrMagnitude) wideHorizontalVec = az;
            }

            if (rend != null)
            {
                Bounds wb = rend.bounds;
                SanitizeDistantAttachedParts(wb);
                doorWidth = wideHorizontalVec.magnitude > 0.2f
                    ? wideHorizontalVec.magnitude
                    : Mathf.Max(0.4f, Mathf.Max(wb.size.x, wb.size.z));
                doorThickness = Mathf.Clamp(Mathf.Min(wb.size.x, wb.size.z), 0.05f, doorWidth * 0.35f);
                doorHeight = Mathf.Max(1.0f, wb.size.y);

                if (wideHorizontalVec.sqrMagnitude > 0.01f)
                {
                    slideWorldAxis = wideHorizontalVec.normalized;
                }
                else
                {
                    slideWorldAxis = wb.size.x >= wb.size.z ? Vector3.right : Vector3.forward;
                }

                // Nếu chưa đặt object con 'hinge' riêng -> tự đặt điểm bản lề ở mép đối diện Tay Nắm (hoặc mép cánh cửa)
                if (hingePivot == transform)
                {
                    bool placedOppositeHandle = false;
                    if (attachedParts != null && attachedParts.Length > 0)
                    {
                        for (int i = 0; i < attachedParts.Length; i++)
                        {
                            Transform part = attachedParts[i];
                            if (part == null) continue;
                            Renderer pr = part.GetComponentInChildren<Renderer>();
                            Vector3 partCenter = pr != null ? pr.bounds.center : part.position;
                            Vector3 toHandle = partCenter - wb.center;
                            toHandle.y = 0f;
                            float handleDot = Vector3.Dot(toHandle, slideWorldAxis);
                            if (Mathf.Abs(handleDot) > doorWidth * 0.10f)
                            {
                                // Tay nắm nằm phía nào -> đặt bản lề sang mép ĐỐI DIỆN
                                hingeWorldPos = wb.center - Mathf.Sign(handleDot) * slideWorldAxis * (doorWidth * 0.5f);
                                placedOppositeHandle = true;
                                break;
                            }
                        }
                    }

                    if (!placedOppositeHandle)
                    {
                        Vector3 pivotCheck = wb.center - transform.position;
                        pivotCheck.y = 0f;
                        if (pivotCheck.magnitude < doorWidth * 0.35f)
                        {
                            hingeWorldPos = wb.center - slideWorldAxis * (doorWidth * 0.5f);
                        }
                    }
                }

                // Nếu người dùng bật Đổi Bên Bản Lề -> đảo gương sang mép đối diện của cánh cửa
                if (flipHingeEdge)
                {
                    Vector3 horizOff = hingeWorldPos - wb.center;
                    horizOff.y = 0f;
                    if (horizOff.sqrMagnitude < 0.001f)
                    {
                        hingeWorldPos = wb.center + slideWorldAxis * (doorWidth * 0.5f);
                    }
                    else
                    {
                        hingeWorldPos = new Vector3(wb.center.x - horizOff.x, hingeWorldPos.y, wb.center.z - horizOff.z);
                    }
                }

                closedCenterOffsetFromHinge = wb.center - hingeWorldPos;
                Vector3 horiz = new Vector3(closedCenterOffsetFromHinge.x, 0f, closedCenterOffsetFromHinge.z);
                initialBladeDir = horiz.sqrMagnitude > 0.0001f ? horiz.normalized : slideWorldAxis;
            }
            else
            {
                closedCenterOffsetFromHinge = transform.right * 0.5f;
                initialBladeDir = transform.right;
                slideWorldAxis = transform.right;
            }

            if (motionMode == DoorMotionMode.SlideUp)
            {
                slideWorldAxis = Vector3.up;
                slideWorldDistance = doorHeight * Mathf.Clamp(slideWidthRatio, 0.5f, 1.15f);
            }
            else
            {
                slideWorldDistance = doorWidth * Mathf.Clamp(slideWidthRatio, 0.5f, 1.15f);

                // Nếu là cửa đôi trượt 2 cánh (Door_left <-> Door_right), tự động căn hướng trượt TÁCH RỜI nhau sang 2 bên
                if (motionMode == DoorMotionMode.SlideSide && pairedDoor != null)
                {
                    Renderer pairRend = pairedDoor.GetComponentInChildren<Renderer>();
                    if (rend != null && pairRend != null)
                    {
                        Vector3 awayFromPair = rend.bounds.center - pairRend.bounds.center;
                        awayFromPair.y = 0f;
                        if (awayFromPair.sqrMagnitude > 0.001f &&
                            Vector3.Dot(slideWorldAxis * slideDirectionSign, awayFromPair) < 0f)
                        {
                            slideDirectionSign = -slideDirectionSign;
                        }
                    }
                }
            }
        }

        private void CreateDoorNavMeshObstacle()
        {
            GameObject obsObj = new GameObject($"DoorNavObstacle_{gameObject.name}");
            navObstacleTransform = obsObj.transform;
            UpdateNavObstacleTransform();

            float thicknessPad = Mathf.Clamp(doorWidth * 0.06f, 0.06f, 1.5f);
            doorNavObstacle = obsObj.AddComponent<NavMeshObstacle>();
            doorNavObstacle.shape = NavMeshObstacleShape.Box;
            doorNavObstacle.center = Vector3.zero;
            doorNavObstacle.size = new Vector3(doorThickness + thicknessPad, doorHeight * 0.9f, doorWidth * 0.78f);
            doorNavObstacle.carving = true;
            doorNavObstacle.carveOnlyStationary = false;
            doorNavObstacle.carvingMoveThreshold = Mathf.Max(0.05f, doorWidth * 0.03f);
            doorNavObstacle.carvingTimeToStationary = 0.1f;
            doorNavObstacle.enabled = true;
        }

        private void UpdateNavObstacleTransform()
        {
            if (navObstacleTransform == null) return;

            if (motionMode == DoorMotionMode.RotateHinge)
            {
                Quaternion rot = Quaternion.Euler(0f, currentAngle, 0f);
                Vector3 bladeCenter = hingeWorldPos + rot * closedCenterOffsetFromHinge;
                Quaternion bladeOrientation = Quaternion.LookRotation(rot * initialBladeDir, Vector3.up);
                navObstacleTransform.SetPositionAndRotation(bladeCenter, bladeOrientation);
            }
            else
            {
                Vector3 slideOffset = slideWorldAxis * (slideDirectionSign * slideWorldDistance * currentSlideProgress);
                Vector3 bladeCenter = (hingeWorldPos + closedCenterOffsetFromHinge) + slideOffset;
                Quaternion bladeOrientation = Quaternion.LookRotation(initialBladeDir, Vector3.up);
                navObstacleTransform.SetPositionAndRotation(bladeCenter, bladeOrientation);
            }
        }

        private void OnDestroy()
        {
            if (navObstacleTransform != null)
            {
                Destroy(navObstacleTransform.gameObject);
            }
            if (runtimeTriggerZoneObj != null)
            {
                Destroy(runtimeTriggerZoneObj);
            }
        }

        private void OnEnable()
        {
            if (runtimeTriggerZoneObj != null)
            {
                runtimeTriggerZoneObj.SetActive(true);
            }
        }

        private void OnDisable()
        {
            if (runtimeTriggerZoneObj != null)
            {
                runtimeTriggerZoneObj.SetActive(false);
            }
            if (isShowingPopup)
            {
                ClosePasscodePopup();
            }
            if (ActiveTriggerDoor == this)
            {
                ActiveTriggerDoor = null;
                GameHUDManager.Instance.SetInteractPrompt(string.Empty);
            }
        }

        private void OnTriggerEnter(Collider other)
        {
            if (!IsPlayerCollider(other, out FirstPersonController fp))
            {
                return;
            }

            cachedPlayer = fp;
            if (!isPlayerInsideTrigger)
            {
                isPlayerInsideTrigger = true;
                ActiveTriggerDoor = this;

                if (doorType == DoorType.Passcode && !isUnlocked && autoPopupOnTriggerEnter)
                {
                    OpenPasscodePopup();
                }
                else
                {
                    RefreshDoorPromptUI();
                }
            }
        }

        private void OnTriggerExit(Collider other)
        {
            if (!IsPlayerCollider(other, out _))
            {
                return;
            }

            ExitDoorZone();
        }

        private void ExitDoorZone()
        {
            isPlayerInsideTrigger = false;
            if (ActiveTriggerDoor == this)
            {
                if (pairedDoor != null && pairedDoor.isPlayerInsideTrigger)
                {
                    ActiveTriggerDoor = pairedDoor;
                    pairedDoor.RefreshDoorPromptUI();
                }
                else
                {
                    ActiveTriggerDoor = null;
                    GameHUDManager.Instance.SetInteractPrompt(string.Empty);
                }
            }

            if (isShowingPopup)
            {
                ClosePasscodePopup();
            }
        }

        private bool IsPlayerCollider(Collider col, out FirstPersonController fp)
        {
            fp = null;
            if (col == null) return false;

            if (col.CompareTag("Player"))
            {
                fp = col.GetComponentInParent<FirstPersonController>();
                return true;
            }

            fp = col.GetComponentInParent<FirstPersonController>();
            return fp != null;
        }

        private void Update()
        {
            if (GameFlowManager.IsGameplayBlocked) return;

            UpdateDoorMotion();

            if (!isPlayerInsideTrigger) return;

            Keyboard kb = Keyboard.current;
            if (kb == null) return;

            if (CircuitPuzzleUI.IsPuzzleOpen) return;

            if (isShowingPopup)
            {
                HandlePopupKeyboardInput(kb);
                return;
            }

            if (kb.eKey.wasPressedThisFrame)
            {
                // Chống kích hoạt 2 lần trong cùng 1 frame khi Player đứng trong vùng Trigger chồng nhau của Cửa Đôi (Left + Right)
                if (Time.frameCount == lastDoorInteractFrame) return;
                lastDoorInteractFrame = Time.frameCount;

                // Hủy tàng hình ngay lập tức khi tương tác mở cửa (GDD Bảng 6.4)
                DNAAbilitySystem dna = cachedPlayer != null ? cachedPlayer.GetComponent<DNAAbilitySystem>() : null;
                if (dna != null) dna.CancelCloakOnAction();

                if (requiresServerLockdownLift && !IsServerRoomLockdownLifted)
                {
                    AudioManager.Instance.PlayDoorLocked(transform.position);
                    QuestManager.Instance.OnDiscoveredServerLockdownDoor();
                    GameHUDManager.Instance.ShowNotification("PHÒNG SERVER ĐANG BỊ PHONG TỎA! Hãy vào Phòng Giám Đốc (CĐ6) để bấm nút gỡ phong tỏa.", 3.4f);
                    return;
                }

                if (requiresFusePower && !IsElectricPowerUnlocked)
                {
                    TryOpenFuseCircuitPuzzle();
                    return;
                }

                if (doorType == DoorType.Passcode && !isUnlocked)
                {
                    if (Time.time < keypadLockoutEndTime)
                    {
                        float remain = Mathf.Ceil(keypadLockoutEndTime - Time.time);
                        AudioManager.Instance.PlayKeypadDenied();
                        GameHUDManager.Instance.ShowNotification($"Bàn phím đang bị khóa an ninh! Chờ {remain:0} giây.", 2.0f);
                        return;
                    }
                    OpenPasscodePopup();
                }
                else if (doorType == DoorType.Keycard && !isUnlocked)
                {
                    TryUnlockWithKeycard();
                }
                else
                {
                    isBlockedStopped = false;
                    isOpen = !isOpen;
                    AudioManager.Instance.PlayDoorToggle(transform.position, motionMode != DoorMotionMode.RotateHinge, isOpen);
                    if (pairedDoor != null)
                    {
                        pairedDoor.SyncOpenStateFromPartner(isOpen, isUnlocked);
                    }
                    RefreshDoorPromptUI();
                }
            }
        }

        private void TryUnlockWithKeycard()
        {
            InventoryManager inv = cachedPlayer != null ? cachedPlayer.GetComponent<InventoryManager>() : null;
            if (inv != null && (inv.HasItem(requiredKeycardId) || inv.HasItem(requiredKeycardName)))
            {
                isUnlocked = true;
                isBlockedStopped = false;
                isOpen = true;
                if (pairedDoor != null)
                {
                    pairedDoor.SyncOpenStateFromPartner(true, true);
                }
                AudioManager.Instance.PlayKeypadGranted();
                AudioManager.Instance.PlayDoorToggle(transform.position, motionMode != DoorMotionMode.RotateHinge, true);
                RefreshDoorPromptUI();
                GameHUDManager.Instance.ShowNotification($"Đã quẹt {requiredKeycardName}! Mở {doorTitle}.", 2.0f);
            }
            else
            {
                AudioManager.Instance.PlayDoorLocked(transform.position);
                if (string.Equals(requiredKeycardId, "keycard_archive", System.StringComparison.OrdinalIgnoreCase))
                {
                    QuestManager.Instance.OnDiscoveredArchiveKeycardDoor();
                }
                GameHUDManager.Instance.ShowNotification($"Cửa bị khóa! Cần {requiredKeycardName} để mở.", 2.2f);
            }
        }

        private bool HasPlayerFuse(out InventoryManager inv)
        {
            inv = cachedPlayer != null ? cachedPlayer.GetComponent<InventoryManager>() : null;
            if (inv == null) inv = FindFirstObjectByType<InventoryManager>();
            return inv != null && (inv.HasCategory(ItemCategory.Fuse) || inv.HasItem("item_fuse"));
        }

        private void TryOpenFuseCircuitPuzzle()
        {
            if (!HasPlayerFuse(out InventoryManager inv))
            {
                AudioManager.Instance.PlayDoorLocked(transform.position);
                QuestManager.Instance.OnDiscoveredLockedElectricDoor(alreadyHasFuse: false);
                GameHUDManager.Instance.ShowNotification("Chưa có Hộp Cầu Chì! Hãy tìm & nhặt Hộp Cầu Chì ở Tầng 1 rồi quay lại gắn vào Cửa Điện.", 3.0f);
                return;
            }

            QuestManager.Instance.OnDiscoveredLockedElectricDoor(alreadyHasFuse: true);
            GameHUDManager.Instance.SetInteractPrompt(string.Empty);
            GameHUDManager.Instance.OpenCircuitPuzzle(
                doorTitle,
                onSolved: () =>
                {
                    if (inv != null)
                    {
                        inv.ConsumeItemCount("item_fuse", 1);
                    }

                    SetElectricPowerUnlocked(true);
                    isUnlocked = true;
                    isBlockedStopped = false;
                    isOpen = true;
                    if (pairedDoor != null)
                    {
                        pairedDoor.SyncOpenStateFromPartner(true, true);
                    }

                    AudioManager.Instance.PlayFusePlace(transform.position);
                    AudioManager.Instance.PlayKeypadGranted();
                    AudioManager.Instance.PlayDoorToggle(transform.position, motionMode != DoorMotionMode.RotateHinge, true);
                    RefreshDoorPromptUI();
                    GameHUDManager.Instance.ShowNotification("Nối mạch cầu chì thành công! Cửa Điện đã hoạt động — bấm [E] để đóng/mở bình thường (Đã lưu Checkpoint CP2).", 3.5f);
                    QuestManager.Instance.OnElectricDoorRestored();

                    if (cachedPlayer != null)
                    {
                        PlayerHealth ph = cachedPlayer.GetComponent<PlayerHealth>();
                        if (ph != null)
                        {
                            ph.SaveCheckpoint(cachedPlayer.transform.position, cachedPlayer.transform.rotation, "CP2 - Cửa Điện Tầng 1", notify: false);
                        }
                    }
                },
                onClosed: RefreshDoorPromptUI);
        }

        private void RefreshDoorPromptUI()
        {
            if (!isPlayerInsideTrigger || isShowingPopup || CircuitPuzzleUI.IsPuzzleOpen)
            {
                GameHUDManager.Instance.SetInteractPrompt(string.Empty);
                return;
            }

            string promptText;
            if (requiresServerLockdownLift && !IsServerRoomLockdownLifted)
            {
                promptText = "Cửa Phòng Server đang PHONG TỎA (Gỡ tại Phòng Giám Đốc)";
            }
            else if (requiresFusePower && !IsElectricPowerUnlocked)
            {
                promptText = HasPlayerFuse(out _)
                    ? "[E] Gắn Hộp Cầu Chì & Giải Đố Mạch Điện"
                    : "Cửa Điện (Cần tìm & nhặt Hộp Cầu Chì ở Tầng 1)";
            }
            else if (doorType == DoorType.Passcode && !isUnlocked)
            {
                promptText = Time.time < keypadLockoutEndTime
                    ? $"Bàn phím tạm khóa ({Mathf.CeilToInt(keypadLockoutEndTime - Time.time)}s)"
                    : "[E] Nhập mật mã mở cửa";
            }
            else if (doorType == DoorType.Keycard && !isUnlocked)
            {
                promptText = $"[E] Quẹt {requiredKeycardName}";
            }
            else
            {
                string action = isOpen ? "Đóng" : "Mở";
                promptText = motionMode == DoorMotionMode.RotateHinge
                    ? $"[E] {action} cửa"
                    : $"[E] {action} (Cửa trượt)";
            }

            GameHUDManager.Instance.SetInteractPrompt(promptText);
        }

        private void UpdateDoorMotion()
        {
            if (isBlockedStopped) return;

            if (motionMode == DoorMotionMode.RotateHinge)
            {
                UpdateRotateMotion();
            }
            else
            {
                UpdateSlideMotion();
            }
        }

        private void UpdateRotateMotion()
        {
            float targetAngle = isOpen ? openAngle : 0f;
            if (Mathf.Approximately(currentAngle, targetAngle)) return;

            float nextAngle = Mathf.MoveTowards(currentAngle, targetAngle, rotateSpeed * Time.deltaTime);
            if (IsBlockedByPropAtAngle(nextAngle, out DraggableProp blockingProp))
            {
                HandleBlockedByProp(blockingProp, openedRatio: Mathf.Abs(currentAngle) / Mathf.Max(1f, Mathf.Abs(openAngle)));
                return;
            }

            float delta = nextAngle - currentAngle;
            currentAngle = nextAngle;
            transform.RotateAround(hingeWorldPos, Vector3.up, delta);
            SyncAttachedPartsRotate();

            UpdateNavObstacleTransform();
            UpdateNavMeshObstacleState();
        }

        private void UpdateSlideMotion()
        {
            float targetProgress = isOpen ? 1f : 0f;
            if (Mathf.Approximately(currentSlideProgress, targetProgress)) return;

            float stepProgress = (slideSpeed / Mathf.Max(0.1f, slideWorldDistance)) * Time.deltaTime;
            float nextProgress = Mathf.MoveTowards(currentSlideProgress, targetProgress, stepProgress);

            if (IsBlockedByPropAtSlide(nextProgress, out DraggableProp blockingProp))
            {
                HandleBlockedByProp(blockingProp, openedRatio: currentSlideProgress);
                return;
            }

            currentSlideProgress = nextProgress;
            Vector3 offset = slideWorldAxis * (slideDirectionSign * slideWorldDistance * currentSlideProgress);
            transform.position = closedWorldPos + offset;
            SyncAttachedPartsSlide(offset);

            UpdateNavObstacleTransform();
            UpdateNavMeshObstacleState();
        }

        private void HandleBlockedByProp(DraggableProp blockingProp, float openedRatio)
        {
            isBlockedStopped = true;
            if (isOpen && openedRatio < 0.35f)
            {
                isOpen = false;
                RefreshDoorPromptUI();
            }

            if (Time.time - lastBlockedNotifyTime > 1.2f)
            {
                lastBlockedNotifyTime = Time.time;
                GameHUDManager.Instance.ShowNotification($"Cửa đang bị chèn bởi {blockingProp.PropName}! Hãy dọn vật cản trước.", 2.2f);
            }

            UpdateNavMeshObstacleState();
        }

        private void UpdateNavMeshObstacleState()
        {
            if (doorNavObstacle == null) return;

            bool shouldBlock = motionMode == DoorMotionMode.RotateHinge
                ? Mathf.Abs(currentAngle) < 60f
                : currentSlideProgress < 0.65f;

            if (doorNavObstacle.enabled != shouldBlock)
            {
                doorNavObstacle.enabled = shouldBlock;
            }
        }

        private bool IsBlockedByPropAtAngle(float testAngle, out DraggableProp blockingProp)
        {
            blockingProp = null;

            Quaternion curRot = Quaternion.Euler(0f, currentAngle, 0f);
            Vector3 curBladeCenter = hingeWorldPos + curRot * closedCenterOffsetFromHinge;

            Quaternion nextRot = Quaternion.Euler(0f, testAngle, 0f);
            Vector3 nextBladeCenter = hingeWorldPos + nextRot * closedCenterOffsetFromHinge;
            Quaternion nextOrientation = Quaternion.LookRotation(nextRot * initialBladeDir, Vector3.up);

            float sweepMargin = Mathf.Clamp(doorWidth * 0.045f, 0.04f, 1.1f);
            Vector3 halfExtents = new Vector3(
                doorThickness * 0.5f + sweepMargin,
                doorHeight * 0.44f,
                Mathf.Max(0.15f, doorWidth * 0.46f)
            );

            return CheckPropOverlap(curBladeCenter, nextBladeCenter, halfExtents, nextOrientation, out blockingProp);
        }

        private bool IsBlockedByPropAtSlide(float testProgress, out DraggableProp blockingProp)
        {
            blockingProp = null;
            Vector3 baseCenter = hingeWorldPos + closedCenterOffsetFromHinge;
            Vector3 curCenter = baseCenter + slideWorldAxis * (slideDirectionSign * slideWorldDistance * currentSlideProgress);
            Vector3 nextCenter = baseCenter + slideWorldAxis * (slideDirectionSign * slideWorldDistance * testProgress);
            Quaternion orientation = Quaternion.LookRotation(initialBladeDir, Vector3.up);

            Vector3 halfExtents = new Vector3(
                doorThickness * 0.5f + 0.04f,
                doorHeight * 0.44f,
                Mathf.Max(0.15f, doorWidth * 0.46f)
            );

            return CheckPropOverlap(curCenter, nextCenter, halfExtents, orientation, out blockingProp);
        }

        private bool CheckPropOverlap(Vector3 curCenter, Vector3 nextCenter, Vector3 halfExtents, Quaternion orientation, out DraggableProp blockingProp)
        {
            blockingProp = null;
            int hitCount = Physics.OverlapBoxNonAlloc(nextCenter, halfExtents, overlapHits, orientation, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < hitCount; i++)
            {
                Collider c = overlapHits[i];
                if (c == null || c.transform == transform || c.transform.IsChildOf(transform)) continue;

                DraggableProp prop = c.GetComponentInParent<DraggableProp>();
                if (prop != null && !prop.IsCarried)
                {
                    Vector3 propCenter = prop.GetWorldCenter();
                    Vector2 propFlat = new Vector2(propCenter.x, propCenter.z);
                    Vector2 curFlat = new Vector2(curCenter.x, curCenter.z);
                    Vector2 nextFlat = new Vector2(nextCenter.x, nextCenter.z);

                    if ((nextFlat - propFlat).sqrMagnitude <= (curFlat - propFlat).sqrMagnitude + 0.02f)
                    {
                        blockingProp = prop;
                        return true;
                    }
                }
            }
            return false;
        }

        // =====================================================================
        // PHÂN LOẠI TỰ ĐỘNG CỬA TRƯỢT / CỬA QUAY 90° / LOẠI TRỪ CỬA TỦ & THANG MÁY
        // =====================================================================

        public static bool IsNonRoomDoor(GameObject go)
        {
            if (go == null) return true;

            string nLower = go.name.ToLowerInvariant();
            if (nLower.Contains("elevator") ||
                nLower.StartsWith("door2_") ||
                nLower == "door1" ||
                nLower == "door2" ||
                nLower.Contains("frame") ||
                nLower.Contains("cupboard") ||
                nLower.Contains("medrack") ||
                nLower.Contains("morguebox") ||
                nLower.Contains("lockermed") ||
                nLower.Contains("trashcontainer") ||
                nLower.Contains("moitruong") ||
                nLower.Contains("dobitrang") ||
                nLower.Contains("environment") ||
                nLower.Contains("a4_page") ||
                nLower.Contains("table") ||
                nLower.StartsWith("desk_") ||
                nLower.StartsWith("sm_desk"))
            {
                return true;
            }

            // Chặn trường hợp DoorController bị gắn nhầm lên node gốc / container chứa nhiều vật thể con mà không có Mesh riêng
            Renderer selfRend = go.GetComponent<Renderer>();
            if (selfRend == null && go.transform.childCount > 4)
            {
                return true;
            }

            Renderer rend = selfRend;
            if (rend != null && rend.sharedMaterials != null)
            {
                bool hasOnlyNonRoomMats = rend.sharedMaterials.Length > 0;
                for (int i = 0; i < rend.sharedMaterials.Length; i++)
                {
                    Material m = rend.sharedMaterials[i];
                    if (m == null) continue;
                    string ml = m.name.ToLowerInvariant();
                    if (ml.Contains("elevator") ||
                        ml.StartsWith("cupboard_door") ||
                        ml.StartsWith("medrackdoor") ||
                        ml.StartsWith("morguebox_door") ||
                        ml.StartsWith("doord_frame"))
                    {
                        return true;
                    }

                    // Nếu object có cả Door.001 + doorFrame.001 (như Plane_handleBase_0) thì KHÔNG coi là khung tĩnh
                    if (!ml.Contains("frame"))
                    {
                        hasOnlyNonRoomMats = false;
                    }
                }
                if (hasOnlyNonRoomMats) return true;
            }

            return false;
        }

        public static bool IsElevatorOrSlidingDoor(GameObject go)
        {
            return IsNonRoomDoor(go);
        }

        public static bool IsSlidingRoomDoor(GameObject go)
        {
            if (go == null || IsNonRoomDoor(go)) return false;

            string nLower = go.name.ToLowerInvariant();
            string parentLower = go.transform.parent != null ? go.transform.parent.name.ToLowerInvariant() : string.Empty;

            if (nLower.StartsWith("door_slide") ||
                nLower.StartsWith("electric_door") ||
                nLower.Contains("labdoor00") ||
                nLower.Contains("doord_door") ||
                nLower.StartsWith("doord_left") ||
                nLower.StartsWith("doord_right") ||
                nLower.StartsWith("door_left") ||
                nLower.StartsWith("door_right") ||
                nLower.StartsWith("door_l") ||
                nLower.StartsWith("door_r") ||
                parentLower.StartsWith("door_room") ||
                parentLower.Contains("sliding"))
            {
                return true;
            }

            Renderer rend = go.GetComponent<Renderer>();
            if (rend != null && rend.sharedMaterials != null)
            {
                for (int i = 0; i < rend.sharedMaterials.Length; i++)
                {
                    Material m = rend.sharedMaterials[i];
                    if (m == null) continue;
                    string ml = m.name.ToLowerInvariant();
                    if (ml.StartsWith("labdoor00") ||
                        ml.StartsWith("electric_door") ||
                        ml.StartsWith("doord_door"))
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        public static bool IsHingedRoomDoor(GameObject go, out bool isPasscodeDoor)
        {
            isPasscodeDoor = false;
            if (go == null || IsNonRoomDoor(go) || IsSlidingRoomDoor(go)) return false;

            string n = go.name;
            string nLower = n.ToLowerInvariant();

            if (n == "Plane_handleBase_0" || nLower.StartsWith("door_passcode"))
            {
                isPasscodeDoor = true;
                return true;
            }

            Renderer rend = go.GetComponent<Renderer>();
            if (rend != null && rend.sharedMaterials != null)
            {
                for (int i = 0; i < rend.sharedMaterials.Length; i++)
                {
                    Material m = rend.sharedMaterials[i];
                    if (m == null) continue;
                    string ml = m.name.ToLowerInvariant();
                    if (ml.StartsWith("keypad"))
                    {
                        isPasscodeDoor = true;
                        return true;
                    }
                }

                for (int i = 0; i < rend.sharedMaterials.Length; i++)
                {
                    Material m = rend.sharedMaterials[i];
                    if (m == null) continue;
                    string ml = m.name.ToLowerInvariant();
                    if (ml == "door" ||
                        ml.StartsWith("door.001") ||
                        ml.StartsWith("door.002") ||
                        ml.StartsWith("door0m1") ||
                        ml.StartsWith("t_meeting_room_door") ||
                        ml.StartsWith("toiletdoor"))
                    {
                        return true;
                    }
                }
            }

            return n.StartsWith("SM_Door.001_M_TrashDoorDesk") || nLower.StartsWith("door_normal");
        }

        // =====================================================================
        // POPUP MẬT MÃ ĐIỆN TỬ
        // =====================================================================

        private void OpenPasscodePopup()
        {
            isShowingPopup = true;
            IsPasscodePopupOpen = true;
            enteredInput = string.Empty;

            if (triggersDirectorOfficeQuest)
            {
                QuestManager.Instance.OnDiscoveredDirectorPasscodeDoor();
            }
            else if (triggersStartRoomQuest)
            {
                QuestManager.Instance.OnDiscoveredStartRoomPasscodeLock();
            }
            GameHUDManager.Instance.SetInteractPrompt(string.Empty);
            GameHUDManager.Instance.OpenPasscodePopup(
                doorTitle,
                AppendDigit,
                ClearDigits,
                VerifyPasscode,
                ClosePasscodePopup
            );

            if (cachedPlayer != null)
            {
                cachedPlayer.SetHiddenState(cachedPlayer.IsHidden, true);
            }

            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        private void ClosePasscodePopup()
        {
            isShowingPopup = false;
            IsPasscodePopupOpen = false;
            GameHUDManager.Instance.ClosePasscodePopup();

            if (cachedPlayer != null)
            {
                cachedPlayer.SetHiddenState(cachedPlayer.IsHidden, false);
            }

            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;

            if (isPlayerInsideTrigger)
            {
                RefreshDoorPromptUI();
            }
        }

        private void HandlePopupKeyboardInput(Keyboard kb)
        {
            if (kb.escapeKey.wasPressedThisFrame)
            {
                GameFlowManager.ConsumeEscapeThisFrame();
                ClosePasscodePopup();
                return;
            }

            if (kb.backspaceKey.wasPressedThisFrame && enteredInput.Length > 0)
            {
                enteredInput = enteredInput.Substring(0, enteredInput.Length - 1);
                GameHUDManager.Instance.UpdatePasscodeDisplay(enteredInput, "NHẬP MẬT MÃ ĐỂ MỞ CỬA", new Color(0.8f, 0.95f, 1f, 1f));
                return;
            }

            if (kb.enterKey.wasPressedThisFrame || kb.numpadEnterKey.wasPressedThisFrame)
            {
                VerifyPasscode();
                return;
            }

            AppendDigitIfPressed(kb.digit0Key, kb.numpad0Key, '0');
            AppendDigitIfPressed(kb.digit1Key, kb.numpad1Key, '1');
            AppendDigitIfPressed(kb.digit2Key, kb.numpad2Key, '2');
            AppendDigitIfPressed(kb.digit3Key, kb.numpad3Key, '3');
            AppendDigitIfPressed(kb.digit4Key, kb.numpad4Key, '4');
            AppendDigitIfPressed(kb.digit5Key, kb.numpad5Key, '5');
            AppendDigitIfPressed(kb.digit6Key, kb.numpad6Key, '6');
            AppendDigitIfPressed(kb.digit7Key, kb.numpad7Key, '7');
            AppendDigitIfPressed(kb.digit8Key, kb.numpad8Key, '8');
            AppendDigitIfPressed(kb.digit9Key, kb.numpad9Key, '9');
        }

        private void AppendDigitIfPressed(
            UnityEngine.InputSystem.Controls.KeyControl topRowKey,
            UnityEngine.InputSystem.Controls.KeyControl numpadKey,
            char digit)
        {
            if ((topRowKey != null && topRowKey.wasPressedThisFrame) ||
                (numpadKey != null && numpadKey.wasPressedThisFrame))
            {
                AppendDigit(digit);
            }
        }

        private void AppendDigit(char digit)
        {
            if (enteredInput.Length < 8)
            {
                enteredInput += digit;
                AudioManager.Instance.PlayKeypadBeep();
                GameHUDManager.Instance.UpdatePasscodeDisplay(enteredInput, "NHẬP MẬT MÃ ĐỂ MỞ CỬA", new Color(0.8f, 0.95f, 1f, 1f));
            }
        }

        private void ClearDigits()
        {
            enteredInput = string.Empty;
            AudioManager.Instance.PlayKeypadBeep();
            GameHUDManager.Instance.UpdatePasscodeDisplay(enteredInput, "NHẬP MẬT MÃ ĐỂ MỞ CỬA", new Color(0.8f, 0.95f, 1f, 1f));
        }

        private void VerifyPasscode()
        {
            if (string.Equals(enteredInput.Trim(), correctPasscode.Trim(), System.StringComparison.Ordinal))
            {
                wrongPasscodeAttempts = 0;
                isUnlocked = true;
                isBlockedStopped = false;
                isOpen = true;
                if (pairedDoor != null)
                {
                    pairedDoor.SyncOpenStateFromPartner(true, true);
                }
                AudioManager.Instance.PlayKeypadGranted();
                AudioManager.Instance.PlayDoorToggle(transform.position, motionMode != DoorMotionMode.RotateHinge, true);
                ClosePasscodePopup();

                string cpName = string.IsNullOrEmpty(unlockCheckpointLabel)
                    ? $"CP - Mở khóa {doorTitle}"
                    : unlockCheckpointLabel;

                GameHUDManager.Instance.ShowNotification($"Mật mã chính xác ({correctPasscode})! Đã mở {doorTitle} (Đã lưu {cpName}).", 3.0f);

                if (triggersDirectorOfficeQuest)
                {
                    QuestManager.Instance.OnDirectorOfficeUnlocked();
                }
                else if (triggersStartRoomQuest)
                {
                    QuestManager.Instance.OnStartRoomUnlocked();
                }

                if (cachedPlayer != null)
                {
                    PlayerHealth ph = cachedPlayer.GetComponent<PlayerHealth>();
                    if (ph != null)
                    {
                        ph.SaveCheckpoint(cachedPlayer.transform.position, cachedPlayer.transform.rotation, cpName, notify: false);
                    }
                }
            }
            else
            {
                wrongPasscodeAttempts++;
                enteredInput = string.Empty;
                AudioManager.Instance.PlayKeypadDenied();

                // GDD: Nhập sai 3 lần phát còi báo động (15m cho CĐ1 / 12m cho CĐ5) và khóa bàn phím 10 giây
                if (wrongPasscodeAttempts >= 3)
                {
                    wrongPasscodeAttempts = 0;
                    keypadLockoutEndTime = Time.time + 10f;
                    float alarmRad = Mathf.Max(5f, wrongPasscodeAlarmRadius);
                    AudioManager.Instance.PlayKeypadAlarm3D(transform.position, 10f);
                    GameEvents.RaiseNoiseEmitted(transform.position, alarmRad);
                    ClosePasscodePopup();
                    GameHUDManager.Instance.ShowNotification($"SAI MẬT MÃ 3 LẦN! Còi báo động vang lên (bán kính {alarmRad:0}m) — Bàn phím bị khóa 10 giây!", 3.5f);
                }
                else
                {
                    GameHUDManager.Instance.UpdatePasscodeDisplay(
                        enteredInput,
                        $"SAI MẬT MÃ!\n{wrongPasscodeAttempts}/3 lần - Sai 3 lần sẽ báo động",
                        new Color(1f, 0.35f, 0.35f, 1f));
                }
            }
        }

#if UNITY_EDITOR
        private void OnDrawGizmosSelected()
        {
            if (motionMode != DoorMotionMode.RotateHinge) return;

            if (!Application.isPlaying)
            {
                ComputeDoorGeometry();
            }

            Renderer r = GetComponentInChildren<Renderer>();
            float minY = r != null ? r.bounds.min.y : hingeWorldPos.y;
            float maxY = r != null ? r.bounds.max.y : hingeWorldPos.y + 2.2f;

            Vector3 pBottom = new Vector3(hingeWorldPos.x, minY, hingeWorldPos.z);
            Vector3 pTop = new Vector3(hingeWorldPos.x, maxY, hingeWorldPos.z);

            Gizmos.color = new Color(0.2f, 1f, 0.35f, 1f);
            Gizmos.DrawLine(pBottom, pTop);
            Gizmos.DrawSphere(pBottom, 0.06f);
            Gizmos.DrawSphere(pTop, 0.06f);
        }
#endif
    }

    public sealed class DoorTriggerRelay : MonoBehaviour
    {
        private DoorController targetDoor;

        public void Initialize(DoorController door)
        {
            targetDoor = door;
        }

        private void OnTriggerEnter(Collider other)
        {
            if (targetDoor != null)
            {
                targetDoor.HandleRelayTriggerEnter(other);
            }
        }

        private void OnTriggerExit(Collider other)
        {
            if (targetDoor != null)
            {
                targetDoor.HandleRelayTriggerExit(other);
            }
        }
    }
}
