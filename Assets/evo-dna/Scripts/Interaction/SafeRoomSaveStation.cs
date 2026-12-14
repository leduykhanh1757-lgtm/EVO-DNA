using UnityEngine;
using EvoDNA.Audio;
using EvoDNA.Player;
using EvoDNA.Systems;
using EvoDNA.UI;

namespace EvoDNA.Interaction
{
    /// <summary>
    /// Trạm Lưu Thủ Công trong Phòng An Toàn (Safe Room SR1 - Phòng Y tế Tầng 1, SR2 - Phòng An ninh Tầng 2):
    /// - Bấm [E] để mở bảng chọn 3 Khe Lưu JSON (Lưu thủ công + cập nhật Checkpoint).
    /// - Tự động chuyển nhạc nền sang BGM_SafeRoom_Calm khi người chơi đứng trong vùng phòng an toàn.
    /// </summary>
    public class SafeRoomSaveStation : MonoBehaviour, IInteractable
    {
        [Header("Safe Room Settings (GDD SR1 / SR2)")]
        [SerializeField] private string stationName = "SR1 - Phòng Y Tế Tầng 1";
        [SerializeField] private bool enableSafeRoomMusic = true;
        [SerializeField] private float safeRoomMusicRadius = 5.5f;

        private FirstPersonController cachedPlayer;
        private bool playerCurrentlyInRoom;

        public string StationName => stationName;

        public void ConfigureStation(string newName, float musicRadius = 5.5f)
        {
            stationName = newName;
            safeRoomMusicRadius = Mathf.Max(2.0f, musicRadius);
        }

        private void Update()
        {
            if (!enableSafeRoomMusic) return;

            if (cachedPlayer == null)
            {
                cachedPlayer = FindFirstObjectByType<FirstPersonController>();
                if (cachedPlayer == null) return;
            }

            float distSqr = (cachedPlayer.transform.position - transform.position).sqrMagnitude;
            bool inside = !GameFlowManager.IsGameplayBlocked && distSqr <= safeRoomMusicRadius * safeRoomMusicRadius;

            if (inside != playerCurrentlyInRoom)
            {
                playerCurrentlyInRoom = inside;
                if (AudioManager.HasInstance)
                {
                    AudioManager.Instance.SetSafeRoomMusic(inside);
                }
            }
        }

        private void OnDisable()
        {
            if (playerCurrentlyInRoom)
            {
                playerCurrentlyInRoom = false;
                if (AudioManager.HasInstance)
                {
                    AudioManager.Instance.SetSafeRoomMusic(false);
                }
            }
        }

        public string GetInteractPrompt()
        {
            return $"[E] Lưu tiến trình ({stationName})";
        }

        public void Interact(GameObject interactor)
        {
            if (GameHUDManager.HasInstance)
            {
                GameHUDManager.Instance.OpenSaveSlotsPopup(isSavingMode: true, stationLabel: stationName);
            }
        }
    }
}
