using UnityEngine;
using EvoDNA.Interaction;
using EvoDNA.UI;

namespace EvoDNA.AI
{
    /// <summary>
    /// Sprint 4: Tủ điều khiển van khí gas (Phòng máy phát Tầng hầm).
    /// Bấm [E] ở tủ để mở van -> khí gas xả ra tại Bồn đỏ (BossGasTrap), cách xa tủ nên người chơi an toàn.
    /// Chỉ hoạt động khi Máy phát điện Tầng hầm đã được sửa.
    /// </summary>
    public class BossGasValvePanel : MonoBehaviour, IInteractable
    {
        [SerializeField] private BossGasTrap gasTrap;

        public string GetInteractPrompt()
        {
            return gasTrap != null ? gasTrap.GetPanelPrompt() : string.Empty;
        }

        public void Interact(GameObject interactor)
        {
            if (gasTrap == null) return;

            if (!BossTrapPower.IsPowered)
            {
                GameHUDManager.Instance.ShowNotification(BossTrapPower.NoPowerNotice, 2.5f);
                return;
            }

            if (gasTrap.ReleaseFromPanel())
            {
                GameHUDManager.Instance.ShowNotification("Đã mở van! Khí gas đang xả ra ở Bồn đỏ.", 2f);
            }
        }
    }
}
