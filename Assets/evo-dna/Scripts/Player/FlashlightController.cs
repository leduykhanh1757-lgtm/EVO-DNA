using UnityEngine;
using UnityEngine.InputSystem;
using EvoDNA.Audio;
using EvoDNA.Systems;
using EvoDNA.UI;
using System.Collections;

namespace EvoDNA.Player
{
    public class FlashlightController : MonoBehaviour
    {
        [Header("Unlock State (Phải nhặt trong phòng mới dùng được)")]
        [SerializeField] private bool hasFlashlight = false;
        [SerializeField] private bool hasUVUpgrade = false;

        [Header("References")]
        [SerializeField] private Light spotLight;

        [Header("Light Settings (Base 1m Scale)")]
        [SerializeField] private Color normalLightColor = new Color(1.0f, 0.98f, 0.9f, 1f);
        [SerializeField] private Color uvLightColor = new Color(0.58f, 0.18f, 1.0f, 1f);
        [SerializeField] private float normalIntensity = 4.5f;
        [SerializeField] private float uvIntensity = 3.5f;
        [SerializeField] private float baseRange = 24f;

        private bool isFlashlightOn;
        private bool isUVMode;
        private FlashlightBattery battery;

        [Header("Battery Flicker Settings")]
        [SerializeField] private int flickerCount = 3;
        [SerializeField] private float flickerInterval = 0.15f;

        private bool isFlickering = false;
        [Header("Flashlight Audio")]
        [SerializeField] private AudioClip switchSound;
        [SerializeField] private AudioClip depletedSound;
        [SerializeField] private float audioVolume = 0.7f;

        private AudioSource flashlightAudioSource;

        public bool HasFlashlight => hasFlashlight;
        public bool HasUVUpgrade => hasUVUpgrade;
        public bool IsFlashlightOn => hasFlashlight && isFlashlightOn;
        public bool IsUVMode => hasUVUpgrade && isUVMode;

        private void Awake()
        {
            battery = GetComponent<FlashlightBattery>();

            flashlightAudioSource = gameObject.AddComponent<AudioSource>();
            flashlightAudioSource.playOnAwake = false;
            flashlightAudioSource.loop = false;
            flashlightAudioSource.spatialBlend = 0f;

            isFlashlightOn = false;

            EnsureSpotLight();
            ApplyLightState();
        }

        public void RestoreFromCheckpoint(bool savedHasFlashlight, bool savedHasUV)
        {
            StopAllCoroutines();
            isFlickering = false;
            hasFlashlight = savedHasFlashlight;
            hasUVUpgrade = savedHasUV;
            isFlashlightOn = false;
            isUVMode = false;
            ApplyLightState();
        }

        public void UnlockFlashlight()
        {
            hasFlashlight = true;
            isFlashlightOn = false;

            EnsureSpotLight();
            ApplyLightState();
        }

        public bool UnlockUVUpgrade()
        {
            if (!hasFlashlight || hasUVUpgrade)
            {
                return false;
            }

            hasUVUpgrade = true;

            GameHUDManager.Instance.ShowNotification("Đã nâng cấp đèn pin! Mở khóa chế độ UV [V]", 4.0f);

            return true;
        }

        private void EnsureSpotLight()
        {
            if (spotLight == null)
            {
                spotLight = GetComponentInChildren<Light>(true);
            }

            if (spotLight == null && Camera.main != null)
            {
                Transform existing = Camera.main.transform.Find("Flashlight_SpotLight");
                if (existing != null)
                {
                    spotLight = existing.GetComponent<Light>();
                }

                if (spotLight == null)
                {
                    GameObject lightObj = new GameObject("Flashlight_SpotLight");
                    lightObj.transform.SetParent(Camera.main.transform, false);
                    lightObj.transform.localPosition = new Vector3(0.12f, -0.08f, 0.15f);
                    lightObj.transform.localRotation = Quaternion.identity;
                    spotLight = lightObj.AddComponent<Light>();
                }
            }
        }

        private void Update()
        {
            if (GameFlowManager.IsGameplayBlocked)
            {
                return;
            }

            // Tự động lắp pin khi đã sở hữu đèn pin
            if (hasFlashlight && battery != null && !battery.HasEnergy)
            {
                battery.TryInstallBattery();
            }

            // Tiêu hao năng lượng khi đèn đang bật
            if (isFlashlightOn && !isFlickering)
            {
                if (battery == null || !battery.DrainBattery(isUVMode, Time.deltaTime))
                {
                    StartCoroutine(BatteryDepletedFlicker());
                }
            }

            Keyboard kb = Keyboard.current;

            if (kb != null && !GameHUDManager.IsAnyOverlayPopupOpen && !isFlickering)
            {
                // Phím Q: Bật / Tắt đèn pin
                if (kb.qKey.wasPressedThisFrame)
                {
                    if (!hasFlashlight)
                    {
                        GameHUDManager.Instance.ShowNotification("Bạn chưa có Đèn Pin!", 2.0f);
                    }
                    else if (isFlashlightOn)
                    {
                        isFlashlightOn = false;
                        ApplyLightState();
                        PlayFlashlightSound(switchSound);

                        GameHUDManager.Instance.ShowNotification("Đèn pin [Q]: TẮT", 1.2f);
                    }
                    else if (battery == null ||
                             !battery.TryInstallBattery())
                    {
                        GameHUDManager.Instance.ShowNotification("Đèn pin chưa có năng lượng! Hãy nhặt viên pin, hệ thống sẽ tự động lắp pin.", 4.0f);
                    }
                    else
                    {
                        isFlashlightOn = true;
                        ApplyLightState();
                        PlayFlashlightSound(switchSound);

                        GameHUDManager.Instance.ShowNotification("Đèn pin [Q]: BẬT", 1.2f);
                    }
                }

                // Chuyển chế độ thường / UV
                if (kb.vKey.wasPressedThisFrame)
                {
                    if (!hasFlashlight)
                    {
                        GameHUDManager.Instance.ShowNotification("Bạn chưa có Đèn Pin!", 2.0f);
                    }
                    else if (!hasUVUpgrade)
                    {
                        GameHUDManager.Instance.ShowNotification("Đèn pin chưa được nâng cấp UV!", 2.5f);
                    }
                    else if (!isFlashlightOn)
                    {
                        GameHUDManager.Instance.ShowNotification("Hãy bật đèn pin [Q] trước!", 2.0f);
                    }
                    else
                    {
                        isUVMode = !isUVMode;
                        ApplyLightState();
                        PlayFlashlightSound(switchSound);

                        GameHUDManager.Instance.ShowNotification(isUVMode ? "Chế độ Đèn UV [V]: BẬT" : "Chế độ Đèn Pin Thường [V]", 1.2f);
                    }
                }
            }

            // Cập nhật trạng thái UV cho hệ thống quái vật
            if (spotLight != null)
            {
                bool uvActive = hasFlashlight &&
                                isFlashlightOn &&
                                isUVMode &&
                                spotLight.enabled;

                GameEvents.RaiseUVLightUpdated(
                    uvActive,
                    spotLight.transform,
                    spotLight.range,
                    spotLight.spotAngle);
            }
        }

        private IEnumerator BatteryDepletedFlicker()
        {
            isFlickering = true;
            PlayFlashlightSound(depletedSound, isDepleted: true);

            // Chập chờn 3 lần
            for (int i = 0; i < flickerCount; i++)
            {
                if (spotLight != null)
                {
                    spotLight.enabled = false;
                }

                yield return new WaitForSeconds(flickerInterval);

                if (spotLight != null)
                {
                    spotLight.enabled = true;
                }

                yield return new WaitForSeconds(flickerInterval);
            }

            // Tắt đèn hoàn toàn
            isFlashlightOn = false;
            isFlickering = false;

            ApplyLightState();

            GameHUDManager.Instance.ShowNotification("Đèn pin đã hết pin!", 2.0f);
        }

        private void PlayFlashlightSound(AudioClip clip, bool isDepleted = false)
        {
            if (flashlightAudioSource != null && clip != null)
            {
                flashlightAudioSource.PlayOneShot(clip, audioVolume);
            }
            else if (isDepleted)
            {
                AudioManager.Instance.PlayFlashlightDepleted();
            }
            else
            {
                AudioManager.Instance.PlayFlashlightClick();
            }
        }

        private void ApplyLightState()
        {
            if (spotLight == null)
            {
                return;
            }

            float scale = Mathf.Max(0.1f, transform.localScale.y);
            float distanceAttenuationCompensation = scale * scale;

            spotLight.type = LightType.Spot;
            spotLight.renderMode = LightRenderMode.ForcePixel;
            spotLight.shadows = LightShadows.Soft;
            spotLight.spotAngle = 55f;
            spotLight.innerSpotAngle = 25f;
            spotLight.range = baseRange * scale;

            spotLight.enabled = hasFlashlight && isFlashlightOn;
            spotLight.color = isUVMode ? uvLightColor : normalLightColor;

            float basePower = isUVMode ? uvIntensity : normalIntensity;
            spotLight.intensity = basePower * distanceAttenuationCompensation;

            if (AudioManager.HasInstance)
            {
                AudioManager.Instance.SetUvHumActive(hasFlashlight && isFlashlightOn && isUVMode);
            }
        }
    }
}
