using UnityEngine;

namespace EvoDNA.Interaction
{
    /// <summary>
    /// Gắn tự động (lúc chạy) lên collider cánh cửa thang máy: bấm [E] khi nhìn vào cánh cửa sẽ mở cửa,
    /// giống nút gọi thang / nút tầng hiện tại. ElevatorController tự thêm, không cần đặt tay trong Scene.
    /// </summary>
    public class ElevatorDoorInteract : MonoBehaviour, IInteractable
    {
        private ElevatorController elevator;

        public void Bind(ElevatorController owner)
        {
            elevator = owner;
        }

        public string GetInteractPrompt()
        {
            if (elevator == null) return string.Empty;
            if (ElevatorManager.IsAnyElevatorTravelling) return "Thang máy đang hoạt động...";
            if (!elevator.HasPower) return "Thang máy chưa có điện";
            if (elevator.IsClosing) return "[E] Mở lại cửa thang máy";
            if (elevator.IsMoving) return "Thang máy đang hoạt động...";
            return elevator.IsOpen ? "[E] Giữ cửa mở" : "[E] Mở cửa thang máy";
        }

        public void Interact(GameObject interactor)
        {
            if (elevator == null || ElevatorManager.IsAnyElevatorTravelling) return;
            elevator.Interact(interactor);
        }
    }
}
