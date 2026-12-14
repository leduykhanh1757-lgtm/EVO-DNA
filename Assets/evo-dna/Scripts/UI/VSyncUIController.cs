using TMPro;
using UnityEngine;
using UnityEngine.UI;
using EvoDNA.Systems;

namespace EvoDNA.UI
{
    /// <summary>
    /// Điều khiển dòng Vertical Sync (V-Sync) trong SettingsCanvas.
    /// Hai nút mũi tên cùng chuyển trạng thái Bật/Tắt.
    /// </summary>
    public class VSyncUIController : MonoBehaviour
    {
        [Header("UI References")]
        [SerializeField] private TMP_Text valueText;
        [SerializeField] private Button previousButton;
        [SerializeField] private Button nextButton;

        private void OnEnable()
        {
            if (previousButton != null)
                previousButton.onClick.AddListener(ToggleVSync);

            if (nextButton != null)
                nextButton.onClick.AddListener(ToggleVSync);

            RefreshValue();
        }

        private void OnDisable()
        {
            if (previousButton != null)
                previousButton.onClick.RemoveListener(ToggleVSync);

            if (nextButton != null)
                nextButton.onClick.RemoveListener(ToggleVSync);
        }

        public void ToggleVSync()
        {
            GameFlowManager manager = GameFlowManager.Instance;
            if (manager == null)
            {
                Debug.LogError("[VSyncUIController] Không tìm thấy GameFlowManager.");
                return;
            }

            manager.ToggleVSync();
            RefreshValue();
        }

        public void RefreshValue()
        {
            if (valueText == null)
                return;

            bool enabled = GameFlowManager.Instance.VSyncEnabled;
            valueText.text = enabled ? "Bật (On)" : "Tắt (Off)";
        }
    }
}
