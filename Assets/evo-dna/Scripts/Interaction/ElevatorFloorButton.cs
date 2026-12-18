using UnityEngine;

namespace EvoDNA.Interaction
{
    public class ElevatorFloorButton : MonoBehaviour, IInteractable
    {
        [Header("Elevator Settings")]
        [SerializeField] private ElevatorManager elevatorManager;
        [SerializeField] private ElevatorManager.Floor sourceFloor;
        [SerializeField] private ElevatorManager.Floor targetFloor;

        // Hiển thị hướng dẫn chọn tầng.
        public string GetInteractPrompt()
        {
            if (elevatorManager == null) return "Chưa kết nối thang máy";

            ElevatorController elevator = elevatorManager.GetElevator(sourceFloor);

            if (elevator == null || !elevator.HasPower) return "Thang máy chưa có điện";
            if (elevatorManager.IsTravelling) return "Thang máy đang hoạt động...";

            // Nút tầng hiện tại dùng để mở, mở lại khi đang đóng, hoặc giữ cửa.
            if (sourceFloor == targetFloor)
            {
                if (elevator.IsClosing) return "[E] Mở lại cửa thang máy";
                if (elevator.IsMoving) return "Thang máy đang hoạt động...";
                return elevator.IsOpen ? "[E] Giữ cửa mở" : "[E] Mở cửa thang máy";
            }

            if (elevator.IsMoving) return "Thang máy đang hoạt động...";
            return "[E] Đến tầng " + targetFloor;
        }

        // Gửi yêu cầu di chuyển đến tầng đã chọn.
        public void Interact(GameObject interactor)
        {
            if (elevatorManager == null || elevatorManager.IsTravelling) return;

            ElevatorController elevator = elevatorManager.GetElevator(sourceFloor);

            if (elevator == null || !elevator.HasPower) return;

            // Mở hoặc đảo chiều mở lại cửa nếu chọn tầng hiện tại.
            if (sourceFloor == targetFloor)
            {
                if (!elevator.IsMoving || elevator.IsClosing)
                {
                    elevator.OpenDoors();
                }
                return;
            }

            if (elevator.IsMoving) return;
            elevatorManager.TravelToFloor(sourceFloor, targetFloor, interactor);
        }
    }
}