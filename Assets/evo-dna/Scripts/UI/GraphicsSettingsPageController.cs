using TMPro;
using EvoDNA.Systems;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Connects the two manually-created rows on Page_Graphics to GameFlowManager.
/// Quality Preset uses the project's configured QualitySettings levels.
/// Shadow Quality independently controls QualitySettings.shadowResolution.
/// </summary>
[DisallowMultipleComponent]
public sealed class GraphicsSettingsPageController : MonoBehaviour
{
    [Header("Quality Preset Row")]
    [SerializeField] private Button qualityPreviousButton;
    [SerializeField] private Button qualityNextButton;
    [SerializeField] private TMP_Text qualityValueText;

    [Header("Shadow Quality Row")]
    [SerializeField] private Button shadowPreviousButton;
    [SerializeField] private Button shadowNextButton;
    [SerializeField] private TMP_Text shadowValueText;

    private GameFlowManager flow;

    private void Awake()
    {
        flow = GameFlowManager.Instance;

        BindButton(qualityPreviousButton, CycleQualityPrevious);
        BindButton(qualityNextButton, CycleQualityNext);
        BindButton(shadowPreviousButton, CycleShadowPrevious);
        BindButton(shadowNextButton, CycleShadowNext);

        RefreshValues();
    }

    private void OnEnable()
    {
        if (flow == null)
            flow = GameFlowManager.Instance;

        RefreshValues();
    }

    private void OnDestroy()
    {
        UnbindButton(qualityPreviousButton, CycleQualityPrevious);
        UnbindButton(qualityNextButton, CycleQualityNext);
        UnbindButton(shadowPreviousButton, CycleShadowPrevious);
        UnbindButton(shadowNextButton, CycleShadowNext);
    }

    private static void BindButton(Button button, UnityEngine.Events.UnityAction action)
    {
        if (button == null) return;
        button.onClick.RemoveListener(action);
        button.onClick.AddListener(action);
    }

    private static void UnbindButton(Button button, UnityEngine.Events.UnityAction action)
    {
        if (button != null)
            button.onClick.RemoveListener(action);
    }

    private void CycleQualityPrevious() => CycleQuality(-1);
    private void CycleQualityNext() => CycleQuality(1);
    private void CycleShadowPrevious() => CycleShadow(-1);
    private void CycleShadowNext() => CycleShadow(1);

    private void CycleQuality(int direction)
    {
        if (flow == null) flow = GameFlowManager.Instance;
        if (flow == null) return;

        flow.CycleQualityPresetBy(direction);
        RefreshValues();
    }

    private void CycleShadow(int direction)
    {
        if (flow == null) flow = GameFlowManager.Instance;
        if (flow == null) return;

        flow.CycleShadowQuality(direction);
        RefreshValues();
    }

    public void RefreshValues()
    {
        if (flow == null) flow = GameFlowManager.Instance;
        if (flow == null) return;

        if (qualityValueText != null)
            qualityValueText.text = ToVietnameseQuality(flow.QualityLabel);

        if (shadowValueText != null)
            shadowValueText.text = ToVietnameseQuality(flow.ShadowQualityLabel);
    }

    private static string ToVietnameseQuality(string value)
    {
        if (string.IsNullOrEmpty(value)) return "Medium (TB)";

        switch (value.Trim().ToLowerInvariant())
        {
            case "very low": return "Very Low (Rất thấp)";
            case "low": return "Low (Thấp)";
            case "medium": return "Medium (TB)";
            case "high": return "High (Cao)";
            default: return value;
        }
    }
}
