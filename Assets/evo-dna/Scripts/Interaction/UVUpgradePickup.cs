using UnityEngine;
using EvoDNA.Audio;
using EvoDNA.Player;
using EvoDNA.UI;

namespace EvoDNA.Interaction
{
    [DisallowMultipleComponent]
    public class UVUpgradePickup : MonoBehaviour, IInteractable
    {
        [SerializeField] private string displayName = "Chip nâng cấp UV";

        public string GetInteractPrompt()
        {
            return $"[E] Nhặt {displayName}";
        }

        public void Interact(GameObject interactor)
        {
            if (interactor == null)
            {
                return;
            }

            FlashlightController flashlight =
                interactor.GetComponent<FlashlightController>();

            if (flashlight == null || !flashlight.HasFlashlight)
            {
                GameHUDManager.Instance.ShowNotification("Bạn cần có đèn pin trước khi nâng cấp!", 3.0f);

                return;
            }

            if (flashlight.HasUVUpgrade)
            {
                GameHUDManager.Instance.ShowNotification("Đèn pin đã được nâng cấp UV!", 2.0f);

                return;
            }

            if (flashlight.UnlockUVUpgrade())
            {
                AudioManager.Instance.PlayItemPickup();
                gameObject.SetActive(false);
            }
        }
    }
}