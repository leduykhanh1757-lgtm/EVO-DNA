using UnityEngine;
using EvoDNA.Player;

namespace EvoDNA.AI
{
    /// <summary>
    /// Sprint 4 - Đạn axit của Subject Zero. Bay thẳng, trúng người chơi gây sát thương, chạm tường thì vỡ.
    /// Tạo lúc chạy (không cần Prefab), tự hủy sau vài giây.
    /// </summary>
    public class BossAcidProjectile : MonoBehaviour
    {
        private Vector3 direction;
        private float speed;
        private float damage;
        private Transform owner;
        private float lifeTime = 3f;
        private const float HitRadius = 0.35f;

        private static Material sharedMaterial;

        public static BossAcidProjectile Spawn(Vector3 origin, Vector3 dir, float speed, float damage, Transform owner)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            go.name = "Boss_AcidSpit";
            Object.Destroy(go.GetComponent<Collider>());
            go.transform.position = origin;
            go.transform.localScale = Vector3.one * 0.35f;

            Renderer r = go.GetComponent<Renderer>();
            if (r != null)
            {
                if (sharedMaterial == null)
                {
                    Shader lit = Shader.Find("Universal Render Pipeline/Lit");
                    sharedMaterial = lit != null ? new Material(lit) : new Material(r.sharedMaterial);
                    Color green = new Color(0.35f, 0.95f, 0.1f);
                    if (sharedMaterial.HasProperty("_BaseColor")) sharedMaterial.SetColor("_BaseColor", green);
                    sharedMaterial.EnableKeyword("_EMISSION");
                    if (sharedMaterial.HasProperty("_EmissionColor")) sharedMaterial.SetColor("_EmissionColor", green * 3f);
                }
                r.sharedMaterial = sharedMaterial;
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }

            BossAcidProjectile p = go.AddComponent<BossAcidProjectile>();
            p.direction = dir.normalized;
            p.speed = speed;
            p.damage = damage;
            p.owner = owner;
            return p;
        }

        private void Update()
        {
            lifeTime -= Time.deltaTime;
            if (lifeTime <= 0f)
            {
                Destroy(gameObject);
                return;
            }

            float step = speed * Time.deltaTime;
            if (Physics.SphereCast(transform.position, HitRadius, direction, out RaycastHit hit, step, ~0, QueryTriggerInteraction.Ignore))
            {
                if (owner == null || !hit.transform.IsChildOf(owner))
                {
                    PlayerHealth ph = hit.collider.GetComponentInParent<PlayerHealth>();
                    if (ph != null)
                    {
                        ph.TakeDamage(damage);
                        FirstPersonController fpc = ph.GetComponent<FirstPersonController>();
                        if (fpc != null) fpc.TriggerCameraShake(0.25f, 0.08f);
                    }
                    Destroy(gameObject);
                    return;
                }
            }

            transform.position += direction * step;
        }
    }
}
