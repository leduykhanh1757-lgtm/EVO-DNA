using UnityEngine;
using EvoDNA.Audio;
using EvoDNA.Interaction;
using EvoDNA.Player;

namespace EvoDNA.AI
{
    /// <summary>
    /// Sprint 4 - Bẫy rò rỉ điện (Tủ cầu dao trong Sảnh Bồn).
    /// Người chơi bấm [E] gạt cầu dao -> vùng sàn quanh "zoneCenter" phóng điện trong activeDuration giây.
    /// Trùm đứng trong vùng bị choáng (lộ Lõi Ký Sinh). Người chơi đứng trong vùng cũng bị giật.
    /// Chỉ hoạt động khi Máy phát điện Tầng hầm đã được sửa (BossTrapPower).
    /// </summary>
    public class BossElectricTrap : MonoBehaviour, IInteractable
    {
        [SerializeField] private Transform zoneCenter;
        [SerializeField] private float zoneRadius = 3f;
        [SerializeField] private float activeDuration = 1.5f;
        [SerializeField] private float cooldown = 15f;
        [SerializeField] private float bossStunDuration = 5f;
        [SerializeField] private float playerDamage = 25f;

        private float activeUntil;
        private float readyTime;
        private bool bossHitThisPulse;
        private bool playerHitThisPulse;
        private Light arcLight;

        private Vector3 ZonePosition => zoneCenter != null ? zoneCenter.position : transform.position;

        public string GetInteractPrompt()
        {
            if (!BossTrapPower.IsPowered) return "Cầu dao không có điện (Sửa Máy phát điện Tầng hầm trước)";
            if (Time.time < activeUntil) return "Đang phóng điện!";
            if (Time.time < readyTime) return $"Cầu dao đang hồi điện ({Mathf.CeilToInt(readyTime - Time.time)}s)";
            return "[E] Gạt cầu dao - Phóng điện vùng sàn ngập nước";
        }

        public void Interact(GameObject interactor)
        {
            if (!BossTrapPower.IsPowered)
            {
                if (EvoDNA.UI.GameHUDManager.HasInstance) EvoDNA.UI.GameHUDManager.Instance.ShowNotification(BossTrapPower.NoPowerNotice, 2.5f);
                return;
            }
            if (Time.time < readyTime) return;

            activeUntil = Time.time + activeDuration;
            readyTime = Time.time + cooldown;
            bossHitThisPulse = false;
            playerHitThisPulse = false;

            if (AudioManager.HasInstance)
            {
                AudioLibrary lib = AudioManager.Instance.Library;
                if (lib != null && lib.trapElectricArc != null)
                {
                    AudioManager.Instance.Play3D(lib.trapElectricArc, ZonePosition, 1f, 3f, 35f);
                }
            }
            EnsureArcLight();
        }

        private void Update()
        {
            bool active = Time.time < activeUntil;
            if (arcLight != null)
            {
                arcLight.enabled = active;
                if (active) arcLight.intensity = Random.Range(4f, 14f);
            }
            if (!active) return;

            Vector3 center = ZonePosition;

            if (!bossHitThisPulse)
            {
                SubjectZeroAI boss = FindFirstObjectByType<SubjectZeroAI>();
                if (boss != null && !boss.IsDead && IsInside(boss.transform.position, center))
                {
                    bossHitThisPulse = true;
                    boss.ApplyStun(bossStunDuration);
                }
            }

            if (!playerHitThisPulse)
            {
                FirstPersonController fpc = FindFirstObjectByType<FirstPersonController>();
                if (fpc != null && IsInside(fpc.transform.position, center))
                {
                    playerHitThisPulse = true;
                    PlayerHealth ph = fpc.GetComponent<PlayerHealth>();
                    if (ph != null) ph.TakeDamage(playerDamage);
                    fpc.TriggerCameraShake(0.4f, 0.12f);
                    if (EvoDNA.UI.GameHUDManager.HasInstance)
                    {
                        EvoDNA.UI.GameHUDManager.Instance.ShowNotification("Bị điện giật! Đừng đứng trong vùng nước khi gạt cầu dao.", 2f);
                    }
                }
            }
        }

        private bool IsInside(Vector3 pos, Vector3 center)
        {
            Vector3 d = pos - center;
            float vertical = Mathf.Abs(d.y);
            d.y = 0f;
            return d.sqrMagnitude <= zoneRadius * zoneRadius && vertical <= 3f;
        }

        private void EnsureArcLight()
        {
            if (arcLight != null) return;
            GameObject go = new GameObject("ElectricTrap_ArcLight");
            go.transform.SetParent(transform, false);
            go.transform.position = ZonePosition + Vector3.up * 0.6f;
            arcLight = go.AddComponent<Light>();
            arcLight.type = LightType.Point;
            arcLight.color = new Color(0.45f, 0.75f, 1f);
            arcLight.range = zoneRadius * 2.5f;
            arcLight.shadows = LightShadows.None;
            arcLight.enabled = false;
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(0.3f, 0.7f, 1f, 0.5f);
            Gizmos.DrawWireSphere(ZonePosition, zoneRadius);
        }
    }
}
