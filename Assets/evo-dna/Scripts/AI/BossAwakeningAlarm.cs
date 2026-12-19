using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using EvoDNA.Audio;
using EvoDNA.Player;
using EvoDNA.Systems;

namespace EvoDNA.AI
{
    /// <summary>
    /// Sprint 4: Hiệu ứng "Báo động đỏ" 5,3 giây, chạy một lần ngay khi thanh tiến trình kích hoạt
    /// Thẻ Từ Cao Cấp (Phòng Server Tầng 2) chạy xong - báo hiệu Subject Zero vừa thức tỉnh dưới Tầng hầm.
    /// Toàn cảnh nhấp nháy đỏ theo nhịp còi + tiếng gầm trầm vọng lên + rung màn hình.
    /// Còi xa dần, tiếng gầm ngân hết rồi mới tắt; nhạc căng thẳng nhỏ (BossActivationController) nối tiếp ngay sau đó.
    /// Mọi thứ tạo lúc chạy và tự khôi phục khi kết thúc: không sửa Scene, không sửa asset, không đụng UI.
    /// </summary>
    public class BossAwakeningAlarm : MonoBehaviour
    {
        private const float Duration = 5.3f;        // tổng thời gian, vừa đủ để tiếng gầm (3.67s / pitch 0.7) ngân hết
        private const float FadeOutTime = 2.2f;     // màu đỏ tan dần ở cuối
        private const float SirenFadeTime = 3.5f;   // còi nhỏ dần như xa đi
        private const float RoarTailFade = 0.3f;    // chỉ vuốt nhẹ đuôi tiếng gầm, không cắt ngang
        private const float PulsePeriod = 1f;       // chu kỳ một nhịp còi
        private const float MinWeight = 0.25f;
        private const float SirenVolume = 0.6f;

        private static BossAwakeningAlarm active;

        private Volume volume;
        private VolumeProfile profile;
        private Color savedSky;
        private Color savedEquator;
        private Color savedGround;
        private bool ambientSaved;

        private FirstPersonController player;
        private bool roared;
        private float elapsed;
        private AudioSource sirenSource;
        private AudioSource roarSource;

        public static void Play()
        {
            if (active != null) return;
            GameObject go = new GameObject("BossAwakeningAlarm_Runtime");
            active = go.AddComponent<BossAwakeningAlarm>();
        }

        private void OnEnable()
        {
            GameEvents.OnPlayerRespawned += StopNow;
        }

        private void OnDisable()
        {
            GameEvents.OnPlayerRespawned -= StopNow;
            Restore();
            if (active == this) active = null;
        }

        private void Start()
        {
            player = FindFirstObjectByType<FirstPersonController>();
            CreateVolume();
            SaveAmbient();
            CreateAudio();
        }

        private void StopNow()
        {
            Destroy(gameObject);
        }

        private void CreateVolume()
        {
            profile = ScriptableObject.CreateInstance<VolumeProfile>();
            profile.name = "BossAwakeningAlarm_Profile";

            ColorAdjustments color = profile.Add<ColorAdjustments>(true);
            color.colorFilter.Override(new Color(1f, 0.32f, 0.28f));
            color.saturation.Override(-25f);
            color.postExposure.Override(0.15f);

            Vignette vignette = profile.Add<Vignette>(true);
            vignette.color.Override(new Color(0.75f, 0f, 0f));
            vignette.intensity.Override(0.55f);
            vignette.smoothness.Override(0.6f);

            volume = gameObject.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.priority = 100f;
            volume.sharedProfile = profile;
            volume.weight = 0f;
        }

        private void SaveAmbient()
        {
            savedSky = RenderSettings.ambientSkyColor;
            savedEquator = RenderSettings.ambientEquatorColor;
            savedGround = RenderSettings.ambientGroundColor;
            ambientSaved = true;
        }

        private void Update()
        {
            elapsed += Time.deltaTime;
            if (elapsed >= Duration)
            {
                Destroy(gameObject);
                return;
            }

            // Nhịp còi: sáng nhanh, tắt dần (giống đèn quay báo động)
            float phase = Mathf.Repeat(elapsed, PulsePeriod) / PulsePeriod;
            float pulse = phase < 0.25f ? phase / 0.25f : 1f - (phase - 0.25f) / 0.75f;
            float envelope = Mathf.SmoothStep(0f, 1f, (Duration - elapsed) / FadeOutTime);
            ApplyWeight(Mathf.Lerp(MinWeight, 1f, Mathf.SmoothStep(0f, 1f, pulse)) * envelope);

            if (!roared)
            {
                roared = true;
                if (roarSource != null) roarSource.Play();
                if (player != null) player.TriggerCameraShake(2.2f, 0.4f);
            }

            UpdateAudio();
        }

        private void ApplyWeight(float w)
        {
            if (volume != null) volume.weight = w;
            Color redAmbient = new Color(0.55f, 0.05f, 0.04f);
            RenderSettings.ambientSkyColor = Color.Lerp(savedSky, redAmbient, w);
            RenderSettings.ambientEquatorColor = Color.Lerp(savedEquator, redAmbient, w);
            RenderSettings.ambientGroundColor = Color.Lerp(savedGround, redAmbient * 0.6f, w);
        }

        private void CreateAudio()
        {
            AudioLibrary lib = AudioManager.HasInstance ? AudioManager.Instance.Library : null;
            if (lib == null) return;
            sirenSource = CreateSource(lib.keypadAlarmLoop, true);
            roarSource = CreateSource(lib.bossRoar, false);
            if (roarSource != null) roarSource.pitch = 0.7f; // gầm trầm như vọng lên từ Tầng hầm
            if (sirenSource != null) sirenSource.Play();
        }

        private AudioSource CreateSource(AudioClip clip, bool loop)
        {
            if (clip == null) return null;
            AudioSource src = gameObject.AddComponent<AudioSource>();
            src.clip = clip;
            src.loop = loop;
            src.playOnAwake = false;
            src.spatialBlend = 0f;
            src.volume = 0f;
            return src;
        }

        // Còi nhỏ dần trước, tiếng gầm ngân tới hết; im khi Pause / Game Over
        private void UpdateAudio()
        {
            float vol = GameFlowManager.IsGameplayBlocked ? 0f : GameFlowManager.CurrentSfxVolume;
            float remain = Duration - elapsed;
            float siren = Mathf.Clamp01(remain / SirenFadeTime);
            if (sirenSource != null) sirenSource.volume = SirenVolume * siren * siren * vol;
            if (roarSource != null) roarSource.volume = 0.9f * Mathf.Clamp01(remain / RoarTailFade) * vol;
        }

        private void Restore()
        {
            if (ambientSaved)
            {
                RenderSettings.ambientSkyColor = savedSky;
                RenderSettings.ambientEquatorColor = savedEquator;
                RenderSettings.ambientGroundColor = savedGround;
                ambientSaved = false;
            }
            if (volume != null) volume.weight = 0f;
            if (profile != null)
            {
                Destroy(profile);
                profile = null;
            }
        }
    }
}
