using System;
using System.Collections;
using UnityEngine;
using EvoDNA.Audio;
using EvoDNA.Player;
using EvoDNA.Systems;
using EvoDNA.UI;

namespace EvoDNA.Interaction
{
    public class GeneratorController : MonoBehaviour
    {
        [Header("Required Items")]
        [SerializeField] private string fuseItemId = "item_generator_fuse";
        [SerializeField] private string tapeItemId = "item_insulation_tape";
        [SerializeField] private int requiredFuses = 2;

        [Header("Generator Settings")]
        [SerializeField] private float startupDuration = 3f;
        [SerializeField] private Light[] poweredLights;
        [SerializeField] private Renderer[] poweredLightFixtures;
        [SerializeField] private Transform poweredLightsRoot;

        // Danh sách đèn có chế độ hoạt động đặc biệt.
        [SerializeField] private GeneratorLight[] specialLights;

        [Header("Generator State")]
        [SerializeField] private int installedFuses;
        [SerializeField] private bool wireRepaired;
        [SerializeField] private bool circuitCompleted;
        [SerializeField] private bool powerRestored;

        private bool isStarting;

        public int InstalledFuses => installedFuses;
        public int RequiredFuses => requiredFuses;
        public bool WireRepaired => wireRepaired;
        public bool CircuitCompleted => circuitCompleted;
        public bool PowerRestored => powerRestored;
        public bool IsStarting => isStarting;

        public bool CanStart =>
            installedFuses >= requiredFuses &&
            wireRepaired &&
            circuitCompleted &&
            !powerRestored &&
            !isStarting;

        public event Action OnStateChanged;
        public event Action OnPowerRestored;

        private void Start()
        {
            CollectPoweredLights();
            UpdatePoweredLights();
        }

        // Lắp từng cầu chì từ hành trang.
        public bool TryInstallFuse(InventoryManager inventory)
        {
            if (inventory == null ||
                installedFuses >= requiredFuses ||
                powerRestored || isStarting)
                return false;

            if (!inventory.ConsumeItemCount(fuseItemId, 1))
                return false;

            installedFuses++;
            AudioManager.Instance.PlayFusePlace(transform.position);
            OnStateChanged?.Invoke();

            if (GameHUDManager.HasInstance)
            {
                GameHUDManager.Instance.ShowNotification($"Đã lắp cầu chì máy phát ({installedFuses}/{requiredFuses}).", 2.0f);
            }
            Debug.Log($"[Generator] Đã lắp cầu chì: " +
                      $"{installedFuses}/{requiredFuses}");

            return true;
        }

        // Tiêu thụ băng dính để sửa dây điện.
        public bool TryRepairWire(InventoryManager inventory)
        {
            if (inventory == null || wireRepaired ||
                powerRestored || isStarting)
                return false;

            if (!inventory.ConsumeItemCount(tapeItemId, 1))
                return false;

            wireRepaired = true;
            AudioManager.Instance.PlayFusePlace(transform.position);
            OnStateChanged?.Invoke();

            if (GameHUDManager.HasInstance)
            {
                GameHUDManager.Instance.ShowNotification("Đã quấn băng dính cách điện sửa dây máy phát!", 2.2f);
            }
            Debug.Log("[Generator] Đã sửa dây điện.");

            return true;
        }

        // Được gọi khi người chơi giải đúng mạch điện.
        public bool CompleteCircuit()
        {
            if (installedFuses < requiredFuses ||
                !wireRepaired || circuitCompleted ||
                powerRestored || isStarting)
                return false;

            circuitCompleted = true;
            AudioManager.Instance.PlayKeypadGranted();
            OnStateChanged?.Invoke();

            if (GameHUDManager.HasInstance)
            {
                GameHUDManager.Instance.ShowNotification("Đã nối mạch điện máy phát! Bấm [E] để gạt cần khởi động.", 2.6f);
            }
            Debug.Log("[Generator] Đã hoàn thành mạch điện.");

            return true;
        }

        // Khởi động khi đủ điều kiện.
        public bool TryStartGenerator()
        {
            if (!CanStart)
                return false;

            isStarting = true;
            StartCoroutine(StartupRoutine());

            return true;
        }

        private IEnumerator StartupRoutine()
        {
            OnStateChanged?.Invoke();
            AudioManager.Instance.SetGeneratorLoop3D(true, transform.position);
            if (GameHUDManager.HasInstance)
            {
                GameHUDManager.Instance.ShowNotification("Đang khởi động máy phát điện Tầng hầm...", startupDuration);
            }

            Debug.Log("[Generator] Đang khởi động...");

            yield return new WaitForSeconds(startupDuration);

            powerRestored = true;
            isStarting = false;

            UpdatePoweredLights();

            OnStateChanged?.Invoke();
            OnPowerRestored?.Invoke();

            AudioManager.Instance.PlayKeypadGranted();
            if (GameHUDManager.HasInstance)
            {
                GameHUDManager.Instance.ShowNotification("Nguồn điện Tầng hầm & Thang máy đã hoạt động! (Đã lưu Checkpoint CP4)", 3.5f);
            }

            PlayerHealth ph = FindFirstObjectByType<PlayerHealth>();
            if (ph != null)
            {
                ph.SaveCheckpoint(ph.transform.position, ph.transform.rotation, "CP4 - Điện Tầng Hầm & Thang Máy", notify: false);
            }

            Debug.Log("[Generator] Đã khôi phục nguồn điện!");
        }

        public void RestoreFromCheckpoint(int savedFuses, bool savedWire, bool savedCircuit, bool savedPower)
        {
            StopAllCoroutines();
            isStarting = false;
            installedFuses = Mathf.Clamp(savedFuses, 0, requiredFuses);
            wireRepaired = savedWire;
            circuitCompleted = savedCircuit;
            powerRestored = savedPower;

            UpdatePoweredLights();
            if (AudioManager.HasInstance)
            {
                AudioManager.Instance.SetGeneratorLoop3D(powerRestored, transform.position);
            }

            OnStateChanged?.Invoke();
            if (powerRestored)
            {
                OnPowerRestored?.Invoke();
            }
        }

        // Tự động tìm tất cả đèn và mặt đèn trong khu vực.
        private void CollectPoweredLights()
        {
            if (poweredLightsRoot == null)
                return;

            poweredLights =
                poweredLightsRoot.GetComponentsInChildren<Light>(true);

            poweredLightFixtures =
                poweredLightsRoot.GetComponentsInChildren<Renderer>(true);

            // Tự động tìm các đèn có GeneratorLight.
            specialLights =
                poweredLightsRoot.GetComponentsInChildren<GeneratorLight>(true);

            Debug.Log($"[Generator] Đã tìm thấy {poweredLights.Length} nguồn sáng " +
                      $"và {poweredLightFixtures.Length} mặt đèn.");

            Debug.Log($"[Generator] Đã tìm thấy {specialLights.Length} đèn đặc biệt.");
        }

        private void UpdatePoweredLights()
        {
            if (poweredLights != null)
            {
                foreach (Light targetLight in poweredLights)
                {
                    if (targetLight == null)
                        continue;

                    // Bỏ qua đèn do GeneratorLight điều khiển.
                    if (targetLight.GetComponentInParent<GeneratorLight>() != null)
                        continue;

                    targetLight.enabled = powerRestored;
                }
            }

            // Đồng bộ mặt đèn với trạng thái nguồn điện.
            if (poweredLightFixtures != null)
            {
                foreach (Renderer fixture in poweredLightFixtures)
                {
                    if (fixture == null)
                        continue;

                    // Bỏ qua mặt đèn do GeneratorLight điều khiển.
                    if (fixture.GetComponentInParent<GeneratorLight>() != null)
                        continue;

                    Material mat = fixture.material;

                    mat.EnableKeyword("_EMISSION");

                    if (powerRestored)
                    {
                        mat.SetColor("_EmissionColor",
                            new Color(0.898f, 0.949f, 1f) * 4f);
                    }
                    else
                    {
                        mat.SetColor("_EmissionColor", Color.black);
                    }
                }
            }

            // Cấp điện cho các đèn có chế độ đặc biệt.
            if (specialLights != null)
            {
                foreach (GeneratorLight specialLight in specialLights)
                {
                    if (specialLight != null &&
                        specialLight.isActiveAndEnabled)
                    {
                        specialLight.SetPower(powerRestored);
                    }
                }
            }
        }
    }


}