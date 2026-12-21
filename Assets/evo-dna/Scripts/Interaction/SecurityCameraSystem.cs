using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using EvoDNA.AI;
using EvoDNA.Audio;
using EvoDNA.Player;
using EvoDNA.Systems;
using EvoDNA.UI;

namespace EvoDNA.Interaction
{
    [System.Serializable]
    public struct SecurityCameraNode
    {
        public string cameraLabel;
        public Camera cameraComponent;
        [Tooltip("Không còn dùng để đếm quái: camera giờ chỉ đếm quái nằm trong khung hình và không bị che khuất")]
        public Transform zoneCenter;
        public float detectionRadius;
    }

    /// <summary>
    /// Hệ thống Camera Giám Sát Phòng An Ninh (CĐ4 - Tầng 2 / SR2):
    /// - Sử dụng 1 RenderTexture dùng chung để tiết kiệm GPU (toàn bộ camera tắt khi không xem).
    /// - Khi mở màn hình CCTV: bật đúng 1 camera đang xem, hỗ trợ chuyển góc [A/D], [1-9] hoặc nút UI, thoát bằng [E / Esc].
    /// - Camera hồng ngoại CCTV giúp phát hiện bóng mờ của quái tàng hình Infiltrator và cảnh báo số lượng quái trong khu vực.
    /// </summary>
    public class SecurityCameraSystem : MonoBehaviour
    {
        public static bool IsViewingCCTV { get; private set; }
        /// <summary>True khi có quái nằm trong khung hình camera đang xem: quái tàng hình hiện rõ như bị chiếu UV.</summary>
        public static bool IsCctvRevealActive { get; private set; }
        public static SecurityCameraSystem ActiveInstance { get; private set; }
        private static int lastCctvToggleFrame = -1;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            IsViewingCCTV = false;
            IsCctvRevealActive = false;
            ActiveInstance = null;
            lastCctvToggleFrame = -1;
        }

        [Header("CĐ4 - Danh sách Camera Tầng 2")]
        [SerializeField] private SecurityCameraNode[] cameras;
        [SerializeField] private int renderTextureWidth = 960;
        [SerializeField] private int renderTextureHeight = 540;
        [SerializeField] private float defaultDetectionRadius = 18f;
        [Tooltip("Quái nằm trong khung hình camera đủ số giây này thì mới báo động")]
        [SerializeField] private float cctvAlertDelay = 1f;
        private float alertStartTime = -1f;
        private int visibleMonsterCount;
        private bool isAlertActive;
        private readonly Plane[] frustumPlanes = new Plane[6];
        private RenderTexture cctvTexture;
        private int currentCameraIndex;
        private float statusRefreshTimer;
        private readonly List<MonsterAI> cachedMonsters = new List<MonsterAI>(16);

        public int CameraCount => cameras != null ? cameras.Length : 0;
        public int CurrentCameraIndex => currentCameraIndex;

        private void Awake()
        {
            EnsureCameraNodesPopulated();
            DisableAllSecurityCameras();
        }

        private void OnDestroy()
        {
            if (ActiveInstance == this)
            {
                CloseMonitor();
                ActiveInstance = null;
            }

            if (cctvTexture != null)
            {
                cctvTexture.Release();
                Destroy(cctvTexture);
                cctvTexture = null;
            }
        }

        private void OnDisable()
        {
            if (ActiveInstance == this && IsViewingCCTV)
            {
                CloseMonitor();
            }
        }

        private void EnsureCameraNodesPopulated()
        {
            if (cameras != null && cameras.Length > 0) return;

            Camera[] childCams = GetComponentsInChildren<Camera>(true);
            if (childCams == null || childCams.Length == 0) return;

            cameras = new SecurityCameraNode[childCams.Length];
            for (int i = 0; i < childCams.Length; i++)
            {
                cameras[i] = new SecurityCameraNode
                {
                    cameraLabel = $"CAM-0{i + 1}: {childCams[i].gameObject.name}",
                    cameraComponent = childCams[i],
                    zoneCenter = childCams[i].transform,
                    detectionRadius = defaultDetectionRadius
                };
            }
        }

        private void EnsureRenderTexture()
        {
            if (cctvTexture != null) return;
            cctvTexture = new RenderTexture(
                Mathf.Clamp(renderTextureWidth, 320, 1920),
                Mathf.Clamp(renderTextureHeight, 180, 1080),
                16,
                RenderTextureFormat.ARGB32);
            cctvTexture.name = "EvoDNA_CCTV_Feed_RT";
            cctvTexture.Create();
        }

        private void DisableAllSecurityCameras()
        {
            alertStartTime = -1f;
            visibleMonsterCount = 0;
            isAlertActive = false;
            IsCctvRevealActive = false;
            if (cameras == null) return;
            for (int i = 0; i < cameras.Length; i++)
            {
                if (cameras[i].cameraComponent != null)
                {
                    cameras[i].cameraComponent.targetTexture = null;
                    cameras[i].cameraComponent.enabled = false;
                }
            }
        }

        public void OpenMonitor(FirstPersonController player)
        {
            if (Time.frameCount == lastCctvToggleFrame) return;

            EnsureCameraNodesPopulated();
            if (cameras == null || cameras.Length == 0)
            {
                if (GameHUDManager.HasInstance)
                {
                    GameHUDManager.Instance.ShowNotification("Hệ thống Camera chưa có góc quay nào được kết nối!", 2.5f);
                }
                return;
            }

            EnsureRenderTexture();

            // Cache danh sách quái 1 lần khi mở CCTV (Zero-GC trong Update)
            cachedMonsters.Clear();
            MonsterAI[] found = FindObjectsByType<MonsterAI>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            for (int i = 0; i < found.Length; i++)
            {
                if (found[i] != null) cachedMonsters.Add(found[i]);
            }

            ActiveInstance = this;
            IsViewingCCTV = true;
            lastCctvToggleFrame = Time.frameCount;
            currentCameraIndex = Mathf.Clamp(currentCameraIndex, 0, cameras.Length - 1);

            if (AudioManager.HasInstance)
            {
                AudioManager.Instance.PlayUiClick();
            }

            if (GameHUDManager.HasInstance)
            {
                string[] labels = new string[cameras.Length];
                for (int i = 0; i < cameras.Length; i++)
                {
                    labels[i] = string.IsNullOrEmpty(cameras[i].cameraLabel)
                        ? $"CAM-0{i + 1}"
                        : cameras[i].cameraLabel;
                }

                GameHUDManager.Instance.OpenCctvOverlay(
                    cctvTexture,
                    labels,
                    currentCameraIndex,
                    SelectCamera,
                    CloseMonitor);
            }

            SelectCamera(currentCameraIndex, playSound: false);
            QuestManager.Instance.OnUsedSecurityCameras();
        }

        public void CloseMonitor()
        {
            if (!IsViewingCCTV && ActiveInstance != this) return;

            DisableAllSecurityCameras();
            IsViewingCCTV = false;
            lastCctvToggleFrame = Time.frameCount;
            if (ActiveInstance == this)
            {
                ActiveInstance = null;
            }

            if (GameHUDManager.HasInstance)
            {
                GameHUDManager.Instance.CloseCctvOverlay();
            }
        }

        public void SelectCamera(int index)
        {
            SelectCamera(index, playSound: true);
        }

        private void SelectCamera(int index, bool playSound)
        {
            if (cameras == null || cameras.Length == 0) return;

            int count = cameras.Length;
            currentCameraIndex = ((index % count) + count) % count;

            DisableAllSecurityCameras();

            SecurityCameraNode node = cameras[currentCameraIndex];
            if (node.cameraComponent != null)
            {
                node.cameraComponent.targetTexture = cctvTexture;
                node.cameraComponent.enabled = true;
            }

            if (playSound && AudioManager.HasInstance)
            {
                AudioManager.Instance.PlayKeypadBeep();
            }

            PushCctvStatusToHud();
        }

        private void Update()
        {
            if (!IsViewingCCTV || ActiveInstance != this) return;
            if (Time.frameCount == lastCctvToggleFrame) return;

            if (GameFlowManager.IsGameplayBlocked)
            {
                CloseMonitor();
                return;
            }

            Keyboard kb = Keyboard.current;
            if (kb != null)
            {
                if (kb.escapeKey.wasPressedThisFrame || kb.eKey.wasPressedThisFrame)
                {
                    GameFlowManager.ConsumeEscapeThisFrame();
                    CloseMonitor();
                    return;
                }

                if (kb.aKey.wasPressedThisFrame || kb.leftArrowKey.wasPressedThisFrame)
                {
                    SelectCamera(currentCameraIndex - 1);
                }
                else if (kb.dKey.wasPressedThisFrame || kb.rightArrowKey.wasPressedThisFrame)
                {
                    SelectCamera(currentCameraIndex + 1);
                }
                else if (kb.digit1Key.wasPressedThisFrame && CameraCount >= 1) SelectCamera(0);
                else if (kb.digit2Key.wasPressedThisFrame && CameraCount >= 2) SelectCamera(1);
                else if (kb.digit3Key.wasPressedThisFrame && CameraCount >= 3) SelectCamera(2);
                else if (kb.digit4Key.wasPressedThisFrame && CameraCount >= 4) SelectCamera(3);
            }

            // Kiểm tra quái trong khung hình mỗi khung hình để quái hiện màu UV ngay khi lọt vào camera
            RefreshCameraDetection();

            statusRefreshTimer -= Time.deltaTime;
            if (statusRefreshTimer <= 0f)
            {
                statusRefreshTimer = 0.25f;
                PushCctvStatusToHud();
            }
        }

        /// <summary>
        /// Chỉ đếm quái thật sự nằm trong khung hình camera đang xem (không bị tường che).
        /// Quái lọt vào khung hình là hiện rõ màu như bị chiếu UV ngay;
        /// ở trong khung hình liên tục đủ cctvAlertDelay giây thì báo động.
        /// </summary>
        private void RefreshCameraDetection()
        {
            if (cameras == null || currentCameraIndex >= cameras.Length)
            {
                visibleMonsterCount = 0;
                isAlertActive = false;
                alertStartTime = -1f;
                IsCctvRevealActive = false;
                return;
            }

            visibleMonsterCount = CountMonstersVisibleToCamera(cameras[currentCameraIndex]);
            if (visibleMonsterCount > 0)
            {
                if (alertStartTime < 0f) alertStartTime = Time.time;
                isAlertActive = Time.time - alertStartTime >= cctvAlertDelay;
                IsCctvRevealActive = true;
            }
            else
            {
                alertStartTime = -1f;
                isAlertActive = false;
                IsCctvRevealActive = false;
            }
        }

        private void PushCctvStatusToHud()
        {
            if (!GameHUDManager.HasInstance || cameras == null || currentCameraIndex >= cameras.Length) return;

            SecurityCameraNode node = cameras[currentCameraIndex];
            string label = string.IsNullOrEmpty(node.cameraLabel) ? $"CAM-0{currentCameraIndex + 1}" : node.cameraLabel;

            RefreshCameraDetection();

            string statusLine = isAlertActive
                ? $"CẢNH BÁO SINH HỌC: PHÁT HIỆN {visibleMonsterCount} THỰC THỂ DI CHUYỂN TRONG VÙNG QUÉT"
                : "TRẠNG THÁI AN NINH: KHÔNG CÓ CHUYỂN ĐỘNG BẤT THƯỜNG";

            GameHUDManager.Instance.UpdateCctvOverlayStatus(currentCameraIndex, label, statusLine, isAlertActive);
        }

        private int CountMonstersVisibleToCamera(SecurityCameraNode node)
        {
            Camera cam = node.cameraComponent;
            if (cam == null) return 0;

            GeometryUtility.CalculateFrustumPlanes(cam, frustumPlanes);
            Vector3 camPos = cam.transform.position;

            int count = 0;
            for (int i = 0; i < cachedMonsters.Count; i++)
            {
                MonsterAI m = cachedMonsters[i];
                if (m == null || !m.isActiveAndEnabled || m.IsDead) continue;

                Collider body = m.GetComponent<Collider>();
                Bounds b = body != null ? body.bounds : new Bounds(m.transform.position + Vector3.up, Vector3.one * 2f);
                if (!GeometryUtility.TestPlanesAABB(frustumPlanes, b)) continue;

                // Quái lọt vào khung hình: kiểm tra phần thân hoặc đầu không bị tường / vật cản che khuất
                Vector3 head = new Vector3(b.center.x, b.max.y - 0.25f, b.center.z);
                if (HasLineOfSight(camPos, b.center, m.transform) || HasLineOfSight(camPos, head, m.transform))
                {
                    count++;
                }
            }
            return count;
        }

        private static bool HasLineOfSight(Vector3 from, Vector3 to, Transform monster)
        {
            if (!Physics.Linecast(from, to, out RaycastHit hit, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                return true;
            }
            return hit.transform == monster || hit.transform.IsChildOf(monster);
        }
    }
}
