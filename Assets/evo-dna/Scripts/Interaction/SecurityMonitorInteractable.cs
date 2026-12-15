using UnityEngine;
using EvoDNA.Player;

namespace EvoDNA.Interaction
{
    /// <summary>
    /// Bàn điều khiển màn hình Camera giám sát trong Phòng An Ninh (CĐ4 - SR2).
    /// Bấm [E] để bật giao diện theo dõi các góc Camera Tầng 2.
    /// </summary>
    public class SecurityMonitorInteractable : MonoBehaviour, IInteractable
    {
        [SerializeField] private SecurityCameraSystem cameraSystem;
        [SerializeField] private string monitorTitle = "Màn Hình Camera An Ninh (CĐ4)";

        public void Configure(SecurityCameraSystem system, string title = "Màn Hình Camera An Ninh (CĐ4)")
        {
            cameraSystem = system;
            monitorTitle = title;
        }

        private void Awake()
        {
            if (cameraSystem == null)
            {
                cameraSystem = GetComponentInParent<SecurityCameraSystem>();
            }
            if (cameraSystem == null)
            {
                cameraSystem = FindFirstObjectByType<SecurityCameraSystem>();
            }
        }

        public string GetInteractPrompt()
        {
            return $"[E] Xem {monitorTitle}";
        }

        public void Interact(GameObject interactor)
        {
            if (cameraSystem == null)
            {
                cameraSystem = FindFirstObjectByType<SecurityCameraSystem>();
            }

            if (cameraSystem == null) return;

            FirstPersonController player = interactor != null ? interactor.GetComponent<FirstPersonController>() : null;
            cameraSystem.OpenMonitor(player);
        }
    }
}
