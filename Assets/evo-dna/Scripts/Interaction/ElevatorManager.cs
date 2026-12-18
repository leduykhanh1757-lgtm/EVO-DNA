using System.Collections;
using UnityEngine;
using EvoDNA.Audio;
using EvoDNA.Player;
using EvoDNA.UI;

namespace EvoDNA.Interaction
{
    public class ElevatorManager : MonoBehaviour
    {
        public enum Floor
        {
            B1,
            F1,
            F2
        }

        [Header("Elevator Controllers")]
        [SerializeField] private ElevatorController elevatorB1;
        [SerializeField] private ElevatorController elevatorF1;
        [SerializeField] private ElevatorController elevatorF2;

        [Header("Arrival Points")]
        [SerializeField] private Transform arrivalB1;
        [SerializeField] private Transform arrivalF1;
        [SerializeField] private Transform arrivalF2;

        [Header("Travel Settings")]
        [SerializeField] private float travelDuration = 8f;

        private bool isTravelling;
        private static int activeTravelCount;

        public bool IsTravelling => isTravelling;
        public static bool IsAnyElevatorTravelling => activeTravelCount > 0;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticTravelState()
        {
            activeTravelCount = 0;
        }

        private void Awake()
        {
            if (elevatorB1 != null && arrivalB1 != null) elevatorB1.RegisterCabinPoint(arrivalB1);
            if (elevatorF1 != null && arrivalF1 != null) elevatorF1.RegisterCabinPoint(arrivalF1);
            if (elevatorF2 != null && arrivalF2 != null) elevatorF2.RegisterCabinPoint(arrivalF2);
        }

        private void OnDestroy()
        {
            if (isTravelling)
            {
                activeTravelCount = Mathf.Max(0, activeTravelCount - 1);
                isTravelling = false;
            }
        }

        // Lấy bộ điều khiển cửa của từng tầng.
        public ElevatorController GetElevator(Floor floor)
        {
            switch (floor)
            {
                case Floor.B1: return elevatorB1;
                case Floor.F1: return elevatorF1;
                case Floor.F2: return elevatorF2;
                default: return null;
            }
        }

        // Lấy vị trí đến của từng tầng.
        private Transform GetArrivalPoint(Floor floor)
        {
            switch (floor)
            {
                case Floor.B1: return arrivalB1;
                case Floor.F1: return arrivalF1;
                case Floor.F2: return arrivalF2;
                default: return null;
            }
        }

        // Yêu cầu di chuyển đến tầng khác.
        public void TravelToFloor(Floor sourceFloor, Floor targetFloor, GameObject interactor)
        {
            if (isTravelling || sourceFloor == targetFloor || interactor == null) return;

            ElevatorController source = GetElevator(sourceFloor);
            ElevatorController target = GetElevator(targetFloor);
            Transform sourceArrivalPoint = GetArrivalPoint(sourceFloor);
            Transform arrivalPoint = GetArrivalPoint(targetFloor);
            FirstPersonController player = interactor.GetComponent<FirstPersonController>();

            if (source == null || target == null || arrivalPoint == null || player == null) return;
            if (!source.HasPower || !target.HasPower) return;
            if (source.IsMoving || target.IsMoving) return;

            StartCoroutine(TravelRoutine(source, target, sourceArrivalPoint, arrivalPoint, player, targetFloor));
        }

        // Quá trình di chuyển giữa các tầng.
        private IEnumerator TravelRoutine(ElevatorController source, ElevatorController target, Transform sourceArrivalPoint, Transform arrivalPoint, FirstPersonController player, Floor targetFloor)
        {
            isTravelling = true;
            activeTravelCount++;
            player.SetElevatorLock(true);

            // Nếu người chơi đang đứng sát khung cửa khi bấm chọn tầng -> kéo gọn vào trong cabin trước khi đóng cửa
            if (sourceArrivalPoint != null && source.IsPlayerInDoorway())
            {
                player.TeleportToElevator(sourceArrivalPoint, preserveLookRotation: true);
            }

            // Đóng cửa tầng xuất phát.
            source.CloseDoors(forceClose: true);
            yield return new WaitUntil(() => !source.IsMoving);

            // Đảm bảo cửa tầng đích đã đóng.
            target.CloseDoors(forceClose: true);
            yield return new WaitUntil(() => !target.IsMoving);

            // Mô phỏng thời gian thang máy di chuyển kèm âm thanh chạy & thông báo
            string floorName = targetFloor == Floor.B1 ? "Tầng Hầm (B1)" : (targetFloor == Floor.F1 ? "Tầng 1 (F1)" : "Tầng 2 (F2)");
            AudioManager.Instance.SetElevatorMoveLoop(true);
            if (GameHUDManager.HasInstance)
            {
                GameHUDManager.Instance.ShowNotification($"Thang máy đang di chuyển đến {floorName}...", travelDuration);
            }
            yield return new WaitForSeconds(travelDuration);

            AudioManager.Instance.SetElevatorMoveLoop(false);
            AudioManager.Instance.PlayElevatorBell(arrivalPoint.position);

            // Dịch chuyển người chơi đến tầng đích.
            player.TeleportToElevator(arrivalPoint);

            // Mở cửa tầng đích.
            target.OpenDoors();
            yield return new WaitUntil(() => !target.IsMoving);

            player.SetElevatorLock(false);
            isTravelling = false;
            activeTravelCount = Mathf.Max(0, activeTravelCount - 1);

            if (GameHUDManager.HasInstance)
            {
                GameHUDManager.Instance.ShowNotification($"Đã đến {floorName}! (Đã lưu Checkpoint)", 2.8f);
            }

            PlayerHealth ph = player.GetComponent<PlayerHealth>();
            if (ph != null)
            {
                string cpName = targetFloor == Floor.F2 ? "CP4 - Tới Tầng 2 (F2)" : $"Checkpoint - {floorName}";
                ph.SaveCheckpoint(player.transform.position, player.transform.rotation, cpName, notify: false);
            }
        }
    }
}