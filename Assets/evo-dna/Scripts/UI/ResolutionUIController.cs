
using UnityEngine;
using TMPro;
using EvoDNA.Systems;

namespace EvoDNA.UI
{
    public class ResolutionUIController : MonoBehaviour
    {
        [Header("UI References")]
        [SerializeField] private TMP_Text valueText;

        private GameFlowManager gameFlow;

        private void Awake()
        {
            gameFlow = GameFlowManager.Instance;
        }

        private void Start()
        {
            RefreshValue();
        }

        public void PreviousResolution()
        {
            if (gameFlow == null)
                gameFlow = GameFlowManager.Instance;

            if (gameFlow == null) return;

            gameFlow.CycleResolution(-1);
            RefreshValue();
        }

        public void NextResolution()
        {
            if (gameFlow == null)
                gameFlow = GameFlowManager.Instance;

            if (gameFlow == null) return;

            gameFlow.CycleResolution(1);
            RefreshValue();
        }

        private void RefreshValue()
        {
            if (valueText == null || gameFlow == null)
                return;

            valueText.text = gameFlow.ResolutionLabel;
        }
    }
}
