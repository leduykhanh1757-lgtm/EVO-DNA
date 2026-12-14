using TMPro;
using UnityEngine;
using UnityEngine.UI;
using EvoDNA.Systems;

namespace EvoDNA.UI
{
    /// <summary>
    /// Connects the three scene-built Audio settings sliders to GameFlowManager.
    /// Attach this component to Page_Audio and assign the references in the Inspector.
    /// </summary>
    public class AudioSettingsPageController : MonoBehaviour
    {
        [Header("Sliders")]
        [SerializeField] private Slider masterVolumeSlider;
        [SerializeField] private Slider effectsVolumeSlider;
        [SerializeField] private Slider musicVolumeSlider;

        [Header("Percentage labels (optional)")]
        [SerializeField] private TMP_Text masterValueText;
        [SerializeField] private TMP_Text effectsValueText;
        [SerializeField] private TMP_Text musicValueText;

        private GameFlowManager flow;

        private void OnEnable()
        {
            flow = GameFlowManager.Instance;
            if (flow == null)
            {
                Debug.LogError("[AudioSettingsPageController] Không tìm thấy GameFlowManager.", this);
                return;
            }

            ConfigureSlider(masterVolumeSlider, flow.MasterVolume, OnMasterVolumeChanged);
            ConfigureSlider(effectsVolumeSlider, flow.SfxVolume, OnEffectsVolumeChanged);
            ConfigureSlider(musicVolumeSlider, flow.MusicVolume, OnMusicVolumeChanged);

            RefreshValueLabels();
        }

        private void OnDisable()
        {
            if (masterVolumeSlider != null)
                masterVolumeSlider.onValueChanged.RemoveListener(OnMasterVolumeChanged);

            if (effectsVolumeSlider != null)
                effectsVolumeSlider.onValueChanged.RemoveListener(OnEffectsVolumeChanged);

            if (musicVolumeSlider != null)
                musicVolumeSlider.onValueChanged.RemoveListener(OnMusicVolumeChanged);
        }

        private static void ConfigureSlider(Slider slider, float initialValue, UnityEngine.Events.UnityAction<float> callback)
        {
            if (slider == null) return;

            slider.minValue = 0f;
            slider.maxValue = 1f;
            slider.wholeNumbers = false;
            slider.SetValueWithoutNotify(Mathf.Clamp01(initialValue));
            slider.onValueChanged.RemoveListener(callback);
            slider.onValueChanged.AddListener(callback);
        }

        private void OnMasterVolumeChanged(float value)
        {
            if (flow == null) return;
            flow.SetMasterVolume(value);
            SetPercentage(masterValueText, value);
        }

        private void OnEffectsVolumeChanged(float value)
        {
            if (flow == null) return;
            flow.SetSfxVolume(value);
            SetPercentage(effectsValueText, value);
        }

        private void OnMusicVolumeChanged(float value)
        {
            if (flow == null) return;
            flow.SetMusicVolume(value);
            SetPercentage(musicValueText, value);
        }

        /// <summary>Refreshes the visible sliders immediately after settings are reset or reloaded.</summary>
        public void RefreshFromSettings(GameFlowManager settingsFlow = null)
        {
            if (settingsFlow != null) flow = settingsFlow;
            if (flow == null) flow = GameFlowManager.Instance;
            if (flow == null) return;

            if (masterVolumeSlider != null)
                masterVolumeSlider.SetValueWithoutNotify(Mathf.Clamp01(flow.MasterVolume));
            if (effectsVolumeSlider != null)
                effectsVolumeSlider.SetValueWithoutNotify(Mathf.Clamp01(flow.SfxVolume));
            if (musicVolumeSlider != null)
                musicVolumeSlider.SetValueWithoutNotify(Mathf.Clamp01(flow.MusicVolume));

            RefreshValueLabels();
        }

        private void RefreshValueLabels()
        {
            if (flow == null) return;
            SetPercentage(masterValueText, flow.MasterVolume);
            SetPercentage(effectsValueText, flow.SfxVolume);
            SetPercentage(musicValueText, flow.MusicVolume);
        }

        private static void SetPercentage(TMP_Text target, float value)
        {
            if (target != null)
                target.text = $"{Mathf.RoundToInt(Mathf.Clamp01(value) * 100f)} %";
        }
    }
}
