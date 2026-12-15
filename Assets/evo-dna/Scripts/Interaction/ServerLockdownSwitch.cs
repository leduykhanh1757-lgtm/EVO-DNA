using UnityEngine;
using EvoDNA.Audio;
using EvoDNA.Systems;
using EvoDNA.UI;

namespace EvoDNA.Interaction
{
    /// <summary>
    /// Nút Gỡ Phong Tỏa Phòng Server trong Phòng Giám Đốc (CĐ6 - Sprint 3.4):
    /// - Bấm [E] để gỡ phong tỏa toàn bộ cửa Phòng Server (DoorController.SetServerRoomLockdownLifted(true)).
    /// - Đổi đèn LED báo trạng thái Đỏ -> Xanh lá, phát âm thanh xác nhận & hỗ trợ Save/Checkpoint đầy đủ.
    /// </summary>
    public class ServerLockdownSwitch : MonoBehaviour, IInteractable
    {
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        [Header("CĐ6 - Nút Gỡ Phong Tỏa Phòng Server")]
        [SerializeField] private string switchTitle = "Bảng Điều Khiển Gỡ Phong Tỏa Phòng Server";
        [SerializeField] private Renderer statusLedRenderer;
        [SerializeField] private Light statusLight;
        [SerializeField] private Color lockedColor = new Color(0.95f, 0.16f, 0.14f, 1f);
        [SerializeField] private Color unlockedColor = new Color(0.16f, 0.95f, 0.42f, 1f);

        private bool isActivated;
        private Material ledMaterialInstance;

        public bool IsActivated => isActivated;

        public void ConfigureVisuals(Renderer ledRenderer, Light ledLight)
        {
            statusLedRenderer = ledRenderer;
            statusLight = ledLight;
        }

        private void Awake()
        {
            if (statusLedRenderer != null && statusLedRenderer.sharedMaterial != null)
            {
                ledMaterialInstance = new Material(statusLedRenderer.sharedMaterial);
                statusLedRenderer.material = ledMaterialInstance;
            }
            ApplyVisualState();
        }

        private void OnDestroy()
        {
            if (ledMaterialInstance != null)
            {
                Destroy(ledMaterialInstance);
                ledMaterialInstance = null;
            }
        }

        public void RestoreFromCheckpoint(bool savedActivated)
        {
            isActivated = savedActivated;
            ApplyVisualState();
        }

        public string GetInteractPrompt()
        {
            return isActivated
                ? "Phong tỏa Phòng Server đã được gỡ bỏ"
                : $"[E] {switchTitle} (CĐ6)";
        }

        public void Interact(GameObject interactor)
        {
            if (isActivated)
            {
                if (GameHUDManager.HasInstance)
                {
                    GameHUDManager.Instance.ShowNotification("Phòng Server đã được gỡ phong tỏa. Hãy di chuyển sang Phòng Server (CĐ7).", 2.4f);
                }
                return;
            }

            isActivated = true;
            DoorController.SetServerRoomLockdownLifted(true);
            ApplyVisualState();

            if (AudioManager.HasInstance)
            {
                AudioManager.Instance.PlayKeypadGranted();
                AudioManager.Instance.PlayIntercomChime();
            }

            QuestManager.Instance.OnServerLockdownLifted();

            if (GameHUDManager.HasInstance)
            {
                GameHUDManager.Instance.ShowNotification(
                    "ĐÃ GỠ PHONG TỎA PHÒNG SERVER! Hãy mang Thẻ Từ Cao Cấp tới Phòng Server (CĐ7) để kích hoạt.",
                    3.8f);
            }
        }

        private void ApplyVisualState()
        {
            Color targetColor = isActivated ? unlockedColor : lockedColor;

            if (ledMaterialInstance != null)
            {
                if (ledMaterialInstance.HasProperty(BaseColorId)) ledMaterialInstance.SetColor(BaseColorId, targetColor);
                if (ledMaterialInstance.HasProperty(ColorId)) ledMaterialInstance.SetColor(ColorId, targetColor);
                if (ledMaterialInstance.HasProperty(EmissionColorId))
                {
                    ledMaterialInstance.EnableKeyword("_EMISSION");
                    ledMaterialInstance.SetColor(EmissionColorId, targetColor * 1.4f);
                }
            }

            if (statusLight != null)
            {
                statusLight.color = targetColor;
            }
        }
    }
}
