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
            if (elevatorManager.IsTravelling || elevator.IsMoving) return "Thang máy đang hoạt động...";

            // Nút tầng hiện tại dùng để mở hoặc giữ cửa.
            if (sourceFloor == targetFloor)
                return elevator.IsOpen ? "[E] Giữ cửa mở" : "[E] Mở cửa thang máy";

            return "[E] Đến tầng " + targetFloor;
        }

        // Gửi yêu cầu di chuyển đến tầng đã chọn.
        public void Interact(GameObject interactor)
        {
            if (elevatorManager == null || elevatorManager.IsTravelling) return;

            ElevatorController elevator = elevatorManager.GetElevator(sourceFloor);

            if (elevator == null || !elevator.HasPower || elevator.IsMoving) return;

            // Mở cửa nếu chọn tầng hiện tại.
            if (sourceFloor == targetFloor)
            {
                elevator.OpenDoors();
                return;
            }

            elevatorManager.TravelToFloor(sourceFloor, targetFloor, interactor);
        }
    }
}