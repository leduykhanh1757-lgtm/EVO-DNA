using UnityEngine;
using EvoDNA.Audio;
using EvoDNA.Systems;
using EvoDNA.UI;

namespace EvoDNA.Interaction
{
    public class GeneratorInteraction : MonoBehaviour, IInteractable
    {
        [SerializeField] private GeneratorController generator;
        [SerializeField] private GeneratorPuzzleUI generatorPuzzleUI;

        public string GetInteractPrompt()
        {
            if (generator == null)
                return "Chưa kết nối máy phát điện";

            if (generator.PowerRestored)
                return "Máy phát điện đang hoạt động";

            if (generator.IsStarting)
                return "Máy phát điện đang khởi động...";

            if (generator.InstalledFuses < generator.RequiredFuses)
                return $"[E] Lắp cầu chì " +
                       $"({generator.InstalledFuses}/{generator.RequiredFuses})";

            if (!generator.WireRepaired)
                return "[E] Sửa dây điện bằng băng dính";

            if (!generator.CircuitCompleted)
                return "[E] Giải mạch điện máy phát";

            return "[E] Gạt cần khởi động máy phát điện";
        }

        public void Interact(GameObject interactor)
        {
            if (generator == null || interactor == null)
                return;

            if (generator.PowerRestored || generator.IsStarting)
                return;

            InventoryManager inventory =
                interactor.GetComponent<InventoryManager>();

            if (inventory == null)
                return;

            if (generator.InstalledFuses < generator.RequiredFuses)
            {
                if (!generator.TryInstallFuse(inventory))
                {
                    AudioManager.Instance.PlayDoorLocked(transform.position);
                    GameHUDManager.Instance.ShowNotification($"Thiếu Cầu chì máy phát ({generator.InstalledFuses}/{generator.RequiredFuses})!", 2.4f);
                }

                return;
            }

            if (!generator.WireRepaired)
            {
                if (!generator.TryRepairWire(inventory))
                {
                    AudioManager.Instance.PlayDoorLocked(transform.position);
                    GameHUDManager.Instance.ShowNotification("Thiếu Băng dính cách điện để sửa dây máy phát!", 2.4f);
                }

                return;
            }

            if (!generator.CircuitCompleted)
            {
                if (generatorPuzzleUI == null)
                {
                    Debug.LogWarning("[Generator] Chưa kết nối câu đố.");
                    return;
                }

                if (generatorPuzzleUI.IsOpen)
                    return;

                generatorPuzzleUI.OpenPuzzle(() =>
                {
                    generator.CompleteCircuit();
                });

                return;
            }

            generator.TryStartGenerator();
        }
    }
}