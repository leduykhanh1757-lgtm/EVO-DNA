using TMPro;
using UnityEngine;
using EvoDNA.Systems;

public class WindowModeUIController : MonoBehaviour
{
    [SerializeField] private TMP_Text valueText;

    private void Start()
    {
        RefreshLabel();
    }

    public void PreviousMode()
    {
        if (GameFlowManager.Instance == null) return;
        GameFlowManager.Instance.CycleWindowMode(-1);
        RefreshLabel();
    }

    public void NextMode()
    {
        if (GameFlowManager.Instance == null) return;
        GameFlowManager.Instance.CycleWindowMode(1);
        RefreshLabel();
    }

    private void RefreshLabel()
    {
        if (valueText != null && GameFlowManager.Instance != null)
            valueText.text = GameFlowManager.Instance.WindowModeLabel;
    }
}
