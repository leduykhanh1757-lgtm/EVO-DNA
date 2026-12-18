using UnityEngine;
using EvoDNA.Audio;
using EvoDNA.Interaction;
using EvoDNA.Player;

namespace EvoDNA.AI
{
    /// <summary>
    /// Sprint 4 - Bẫy van khí gas (Bình gas trong Sảnh Bồn).
    /// Mở van ở Tủ điều khiển (BossGasValvePanel) hoặc bắn trúng bồn -> xả đám khí gas quanh bồn trong cloudDuration giây.
    /// Chỉ hoạt động khi Máy phát điện Tầng hầm đã được sửa (BossTrapPower).
    /// Trùm đi vào đám khí bị choáng (lộ Lõi Ký Sinh). Người chơi đứng trong khí bị mất máu dần.
    /// Giai đoạn 2 (GDD "xả áp suất để kết liễu"): lúc vừa mở van, bồn xả áp tạo vụ nổ khí nén.
    /// Trùm trong vùng nổ: máu ≤ 25% -> bị kết liễu; còn lại mất 25% máu tối đa (xuyên giáp) + choáng.
    /// Người chơi đứng trong vùng nổ bị mất máu và bị đẩy lùi.
    /// </summary>
    public class BossGasTrap : MonoBehaviour, IInteractable
    {
        [SerializeField] private float cloudRadius = 4.5f;
        [SerializeField] private float cloudDuration = 6f;
        [SerializeField] private float cooldown = 20f;
        [SerializeField] private float bossStunDuration = 5f;
        [SerializeField] private float playerDamagePerSecond = 5f;

        [Header("Giai đoạn 2 - Xả áp suất")]
        [Tooltip("Vụ nổ khí nén chỉ tính trong bấy nhiêu giây đầu sau khi mở van")]
        [SerializeField] private float pressureBlastWindow = 1f;
        [Tooltip("Máu Trùm còn ≤ tỉ lệ này -> xả áp kết liễu ngay")]
        [SerializeField] private float pressureKillHealthRatio = 0.25f;
        [Tooltip("Máu Trùm còn cao hơn -> mất tỉ lệ máu tối đa này (xuyên giáp)")]
        [SerializeField] private float pressureDamageRatio = 0.25f;
        [SerializeField] private float pressurePlayerDamage = 20f;
        [SerializeField] private float pressurePlayerKnockback = 3f;

        private float activeUntil;
        private float readyTime;
        private bool bossHitThisRelease;
        private bool playerBlastedThisRelease;
        private bool pressureRelease;
        private float releaseTime;
        private GameObject cloud;
        private Material cloudMaterial;
        private Vector3 cloudCenter;

        /// <summary>Bấm [E] trực tiếp vào bồn không mở được van - phải dùng Tủ điều khiển.</summary>
        public string GetInteractPrompt()
        {
            return string.Empty;
        }

        /// <summary>Lời nhắc hiển thị khi nhìn vào Tủ điều khiển van khí gas.</summary>
        public string GetPanelPrompt()
        {
            if (!BossTrapPower.IsPowered) return "Tủ điều khiển van khí gas - Không có điện (Sửa Máy phát điện Tầng hầm trước)";
            if (Time.time < activeUntil) return "Khí gas đang rò rỉ!";
            if (Time.time < readyTime) return $"Van gas đang tích áp ({Mathf.CeilToInt(readyTime - Time.time)}s)";
            SubjectZeroAI boss = FindFirstObjectByType<SubjectZeroAI>();
            if (boss != null && !boss.IsDead && boss.IsPhase2) return "[E] XẢ ÁP SUẤT bồn khí gas đỏ (hoặc bắn vào bồn)";
            return "[E] Mở van khí gas bồn đỏ (hoặc bắn vào bồn)";
        }

        public void Interact(GameObject interactor)
        {
        }

        /// <summary>Mở van từ Tủ điều khiển. Trả về true nếu khí được xả.</summary>
        public bool ReleaseFromPanel()
        {
            return Release();
        }

        /// <summary>Bắn trúng bình gas.</summary>
        public void TriggerByShot()
        {
            Release();
        }

        private bool Release()
        {
            if (!BossTrapPower.IsPowered) return false;
            if (Time.time < readyTime) return false;

            activeUntil = Time.time + cloudDuration;
            readyTime = Time.time + cooldown;
            bossHitThisRelease = false;
            playerBlastedThisRelease = false;
            releaseTime = Time.time;
            SubjectZeroAI bossNow = FindFirstObjectByType<SubjectZeroAI>();
            pressureRelease = bossNow != null && !bossNow.IsDead && bossNow.IsPhase2;

            Renderer r = GetComponentInChildren<Renderer>();
            cloudCenter = r != null ? r.bounds.center : transform.position;

            if (AudioManager.HasInstance)
            {
                AudioLibrary lib = AudioManager.Instance.Library;
                if (lib != null && lib.trapGasHiss != null)
                {
                    AudioManager.Instance.Play3D(lib.trapGasHiss, cloudCenter, 1f, 3f, 30f);
                }
            }
            EnsureCloud();

            if (pressureRelease)
            {
                FirstPersonController shaker = FindFirstObjectByType<FirstPersonController>();
                if (shaker != null) shaker.TriggerCameraShake(0.6f, 0.15f);
            }
            return true;
        }

        private void Update()
        {
            bool active = Time.time < activeUntil;
            if (cloud != null)
            {
                cloud.SetActive(active);
                if (active)
                {
                    float t = 1f - (activeUntil - Time.time) / cloudDuration; // 0 -> 1
                    float grow = Mathf.Clamp01(t * 4f);
                    cloud.transform.localScale = Vector3.one * (cloudRadius * 2f * Mathf.Lerp(0.3f, 1f, grow));
                    if (cloudMaterial != null && cloudMaterial.HasProperty("_BaseColor"))
                    {
                        Color c = cloudMaterial.GetColor("_BaseColor");
                        c.a = Mathf.Lerp(0.38f, 0f, Mathf.Clamp01((t - 0.75f) * 4f));
                        cloudMaterial.SetColor("_BaseColor", c);
                    }
                }
            }
            if (!active) return;

            bool inBlastWindow = pressureRelease && Time.time - releaseTime <= pressureBlastWindow;

            if (!bossHitThisRelease)
            {
                SubjectZeroAI boss = FindFirstObjectByType<SubjectZeroAI>();
                if (boss != null && !boss.IsDead && IsInside(boss.transform.position))
                {
                    bossHitThisRelease = true;
                    if (inBlastWindow && boss.IsPhase2)
                    {
                        boss.ApplyPressureBlast(pressureDamageRatio, pressureKillHealthRatio, bossStunDuration);
                    }
                    else
                    {
                        boss.ApplyStun(bossStunDuration);
                    }
                }
            }

            FirstPersonController fpc = FindFirstObjectByType<FirstPersonController>();
            if (fpc != null && IsInside(fpc.transform.position))
            {
                PlayerHealth ph = fpc.GetComponent<PlayerHealth>();
                if (inBlastWindow && !playerBlastedThisRelease)
                {
                    playerBlastedThisRelease = true;
                    if (ph != null) ph.TakeDamage(pressurePlayerDamage, ignoreInvulnerability: true);
                    Vector3 away = fpc.transform.position - cloudCenter;
                    away.y = 0f;
                    fpc.ApplyKnockback(away.sqrMagnitude > 0.01f ? away.normalized : -fpc.transform.forward, pressurePlayerKnockback, 0.3f);
                    fpc.TriggerCameraShake(0.5f, 0.2f);
                }
                if (ph != null) ph.TakeDamage(playerDamagePerSecond * Time.deltaTime, ignoreInvulnerability: true);
            }
        }

        private bool IsInside(Vector3 pos)
        {
            Vector3 d = pos - cloudCenter;
            float vertical = Mathf.Abs(d.y);
            d.y = 0f;
            return d.sqrMagnitude <= cloudRadius * cloudRadius && vertical <= 4f;
        }

        private void EnsureCloud()
        {
            if (cloud != null)
            {
                cloud.transform.position = cloudCenter;
                return;
            }

            cloud = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            cloud.name = "GasTrap_Cloud";
            Destroy(cloud.GetComponent<Collider>());
            // Không gắn làm con của bình gas (bình có tỉ lệ rất lớn) - đặt tự do trong Scene
            cloud.transform.position = cloudCenter;
            cloud.transform.localScale = Vector3.one;

            Renderer r = cloud.GetComponent<Renderer>();
            Shader lit = Shader.Find("Universal Render Pipeline/Lit");
            cloudMaterial = lit != null ? new Material(lit) : new Material(r.sharedMaterial);
            // URP Lit trong suốt (Alpha blend)
            if (cloudMaterial.HasProperty("_Surface")) cloudMaterial.SetFloat("_Surface", 1f);
            if (cloudMaterial.HasProperty("_Blend")) cloudMaterial.SetFloat("_Blend", 0f);
            if (cloudMaterial.HasProperty("_SrcBlend")) cloudMaterial.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            if (cloudMaterial.HasProperty("_DstBlend")) cloudMaterial.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            if (cloudMaterial.HasProperty("_ZWrite")) cloudMaterial.SetFloat("_ZWrite", 0f);
            if (cloudMaterial.HasProperty("_Cull")) cloudMaterial.SetFloat("_Cull", 0f);
            cloudMaterial.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            cloudMaterial.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            if (cloudMaterial.HasProperty("_BaseColor")) cloudMaterial.SetColor("_BaseColor", new Color(0.55f, 0.75f, 0.35f, 0.38f));
            r.sharedMaterial = cloudMaterial;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
        }

        private void OnDestroy()
        {
            if (cloud != null) Destroy(cloud);
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(0.5f, 0.8f, 0.3f, 0.5f);
            Renderer r = GetComponentInChildren<Renderer>();
            Gizmos.DrawWireSphere(r != null ? r.bounds.center : transform.position, cloudRadius);
        }
    }
}
