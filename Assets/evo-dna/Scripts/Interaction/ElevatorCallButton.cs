using UnityEngine;

namespace EvoDNA.Interaction
{
    public class ElevatorCallButton : MonoBehaviour, IInteractable
    {
        [Header("Elevator")]
        [SerializeField] private ElevatorController elevator;
        [SerializeField] private ElevatorManager elevatorManager;

        // Hiển thị hướng dẫn tương tác.
        public string GetInteractPrompt()
        {
            if (elevator == null || elevatorManager == null) return "Chưa kết nối thang máy";

            // Kiểm tra thang máy có đang di chuyển không.
            if (elevatorManager.IsTravelling) return "Thang máy đang hoạt động...";

            return elevator.GetInteractPrompt();
        }

        // Gọi thang máy khi người chơi tương tác.
        public void Interact(GameObject interactor)
        {
            if (elevator == null || elevatorManager == null) return;

            // Không cho phép gọi thang máy khi đang di chuyển.
            if (elevatorManager.IsTravelling) return;

            elevator.Interact(interactor);
        }
    }
}