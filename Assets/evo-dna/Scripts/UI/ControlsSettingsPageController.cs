using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Events;
using TMPro;
using EvoDNA.Systems;

namespace EvoDNA.UI
{
    /// <summary>
    /// Kết nối giao diện Page_Controls được tạo thủ công trong Hierarchy
    /// với các thiết lập trong GameFlowManager.
    /// </summary>
    public class ControlsSettingsPageController : MonoBehaviour
    {
        [Header("Mouse Sensitivity")]
        [SerializeField] private Slider mouseSensitivitySlider;
        [SerializeField] private TMP_Text mouseSensitivityValueText;

        [Header("Invert Mouse Y")]
        [SerializeField] private Button invertPreviousButton;
        [SerializeField] private Button invertNextButton;
        [SerializeField] private TMP_Text invertMouseYValueText;

        private GameFlowManager flow;
        private bool isInitialized;

        private void OnEnable()
        {
            Initialize();
            RefreshValues();
        }

        private void OnDestroy()
        {
            if (mouseSensitivitySlider != null)
                mouseSensitivitySlider.onValueChanged.RemoveListener(HandleSensitivityChanged);

            if (invertPreviousButton != null)
                invertPreviousButton.onClick.RemoveListener(ToggleInvertY);

            if (invertNextButton != null)
                invertNextButton.onClick.RemoveListener(ToggleInvertY);
        }

        private void Initialize()
        {
            flow = GameFlowManager.Instance;
            if (flow == null) return;

            if (!isInitialized)
            {
                if (mouseSensitivitySlider != null)
                {
                    // Giá trị thực của GameFlowManager nằm trong khoảng 0.05–0.50.
                    mouseSensitivitySlider.minValue = 0.05f;
                    mouseSensitivitySlider.maxValue = 0.50f;
                    mouseSensitivitySlider.wholeNumbers = false;
                    mouseSensitivitySlider.onValueChanged.AddListener(HandleSensitivityChanged);
                }

                if (invertPreviousButton != null)
                    invertPreviousButton.onClick.AddListener(ToggleInvertY);

                if (invertNextButton != null)
                    invertNextButton.onClick.AddListener(ToggleInvertY);

                isInitialized = true;
            }
        }

        private void HandleSensitivityChanged(float value)
        {
            if (flow == null) flow = GameFlowManager.Instance;
            if (flow == null) return;

            float target = Mathf.Clamp(Mathf.Round(value * 100f) / 100f, 0.05f, 0.50f);
            float delta = target - flow.MouseSensitivity;

            if (Mathf.Abs(delta) > 0.0001f)
                flow.AdjustMouseSensitivity(delta);

            RefreshValues();
        }

        private void ToggleInvertY()
        {
            if (flow == null) flow = GameFlowManager.Instance;
            if (flow == null) return;

            flow.ToggleInvertY();
            RefreshValues();
        }

        public void RefreshValues()
        {
            if (flow == null) flow = GameFlowManager.Instance;
            if (flow == null) return;

            if (mouseSensitivitySlider != null)
                mouseSensitivitySlider.SetValueWithoutNotify(flow.MouseSensitivity);

            if (mouseSensitivityValueText != null)
                mouseSensitivityValueText.text = flow.MouseSensitivity.ToString("0.00");

            if (invertMouseYValueText != null)
                invertMouseYValueText.text = flow.InvertMouseY ? "Bật (On)" : "Tắt (Off)";
        }
    }
}
