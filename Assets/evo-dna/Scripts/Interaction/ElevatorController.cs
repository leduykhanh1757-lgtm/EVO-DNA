using System.Collections;
using UnityEngine;
using EvoDNA.Audio;
using EvoDNA.UI;

namespace EvoDNA.Interaction
{
    public class ElevatorController : MonoBehaviour, IInteractable
    {
        [Header("Power Settings")]
        [SerializeField] private GeneratorController generator;

        [Header("Elevator Doors")]
        [SerializeField] private Transform leftDoor;
        [SerializeField] private Transform rightDoor;

        [Header("Door Settings")]
        [SerializeField] private float slideDistance = 0.8f;
        [SerializeField] private float doorDuration = 2f;
        [SerializeField] private float autoCloseDelay = 3f;

        private Coroutine autoCloseCoroutine;

        private Vector3 leftOpenPosition;
        private Vector3 rightOpenPosition;

        private Vector3 leftClosedPosition;
        private Vector3 rightClosedPosition;

        private bool isOpen;
        private bool isMoving;

        public bool IsOpen => isOpen;
        public bool IsMoving => isMoving;

        public bool HasPower =>
            generator != null && generator.PowerRestored;

        private void Start()
        {
            if (leftDoor == null || rightDoor == null)
            {
                Debug.LogWarning("[Elevator] Chưa gán cửa.");
                return;
            }

            // Lưu vị trí mở cửa ban đầu.
            leftOpenPosition = leftDoor.position;
            rightOpenPosition = rightDoor.position;

            // Xác định hướng trượt giữa hai cánh cửa.
            Vector3 direction =
                (rightOpenPosition - leftOpenPosition).normalized;

            // Tính vị trí đóng cửa.
            leftClosedPosition =
                leftOpenPosition + direction * slideDistance;

            rightClosedPosition =
                rightOpenPosition - direction * slideDistance;

            isOpen = true;

            // Lắng nghe sự kiện khôi phục nguồn điện.
            if (generator != null)
            {
                generator.OnPowerRestored += HandlePowerRestored;

                if (generator.PowerRestored)
                    HandlePowerRestored();
            }
        }

        // Tự động đóng cửa khi máy phát cấp điện.
        private void HandlePowerRestored()
        {
            CloseDoors();
        }

        // Hủy đăng ký sự kiện khi đối tượng bị hủy.
        private void OnDestroy()
        {
            if (generator != null)
                generator.OnPowerRestored -= HandlePowerRestored;
        }

        public string GetInteractPrompt()
        {
            if (!HasPower)
                return "Thang máy chưa có điện";

            if (isMoving)
                return "Thang máy đang hoạt động...";

            if (isOpen) return "[E] Giữ cửa mở";

            return "[E] Gọi thang máy";
        }

        public void Interact(GameObject interactor)
        {
            if (!HasPower)
            {
                AudioManager.Instance.PlayDoorLocked(transform.position);
                if (GameHUDManager.HasInstance)
                {
                    GameHUDManager.Instance.ShowNotification("Thang máy chưa có điện! Hãy khởi động máy phát điện ở Tầng hầm.", 2.6f);
                }
                return;
            }
            if (isMoving) return;

            OpenDoors();
        }

        // Tự động đóng cửa sau một khoảng thời gian.
        private IEnumerator AutoCloseRoutine()
        {
            yield return new WaitForSeconds(autoCloseDelay);
            autoCloseCoroutine = null;

            if (HasPower && isOpen && !isMoving)
                CloseDoors();
        }

        // Hủy thời gian chờ tự động đóng cửa.
        private void CancelAutoClose()
        {
            if (autoCloseCoroutine == null) return;

            StopCoroutine(autoCloseCoroutine);
            autoCloseCoroutine = null;
        }

        // Mở cửa thang máy.
        public void OpenDoors()
        {
            if (!HasPower || isMoving) return;
            if (leftDoor == null || rightDoor == null) return;

            CancelAutoClose();

            // Nếu cửa đang mở, bắt đầu lại thời gian chờ.
            if (isOpen)
            {
                autoCloseCoroutine = StartCoroutine(AutoCloseRoutine());
                return;
            }

            StartCoroutine(MoveDoors(true));
        }

        // Đóng cửa thang máy.
        public void CloseDoors()
        {
            if (isMoving || !isOpen) return;
            if (leftDoor == null || rightDoor == null) return;

            CancelAutoClose();
            StartCoroutine(MoveDoors(false));
        }

        // Điều khiển chuyển động hai cánh cửa.
        private IEnumerator MoveDoors(bool opening)
        {
            isMoving = true;
            AudioManager.Instance.PlayDoorToggle(transform.position, isSliding: true, opening);

            Vector3 leftStart = leftDoor.position;
            Vector3 rightStart = rightDoor.position;

            Vector3 leftTarget = opening
                ? leftOpenPosition
                : leftClosedPosition;

            Vector3 rightTarget = opening
                ? rightOpenPosition
                : rightClosedPosition;

            float elapsed = 0f;
            float duration = Mathf.Max(0.01f, doorDuration);

            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;

                float t = Mathf.Clamp01(elapsed / duration);

                t = Mathf.SmoothStep(0f, 1f, t);

                leftDoor.position =
                    Vector3.Lerp(leftStart, leftTarget, t);

                rightDoor.position =
                    Vector3.Lerp(rightStart, rightTarget, t);

                yield return null;
            }

            leftDoor.position = leftTarget;
            rightDoor.position = rightTarget;

            isOpen = opening;
            isMoving = false;
            // Bắt đầu đếm thời gian sau khi cửa mở hoàn toàn.
            if (opening && HasPower)
            {
                CancelAutoClose();
                autoCloseCoroutine = StartCoroutine(AutoCloseRoutine());
            }

            Debug.Log(opening ? "[Elevator] Đã mở cửa." : "[Elevator] Đã đóng cửa.");
        }
    }
}