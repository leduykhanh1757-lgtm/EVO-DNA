using UnityEngine;
using EvoDNA.Player;

namespace EvoDNA.Interaction
{
    /// <summary>
    /// Gợi ý ẩn trong bóng tối (vd. mã 97805 trên bảng trắng Phòng Khởi Đầu).
    /// Chữ chỉ hiện dần lên khi người chơi BẬT ĐÈN PIN và chiếu trúng bề mặt này
    /// (trong vùng sáng của đèn, trong tầm, không bị vật cản). Tắt đèn hoặc chiếu ra chỗ khác thì chữ mờ dần.
    /// Gắn vào một Renderer có vật liệu trong suốt (_BaseColor).
    /// </summary>
    [RequireComponent(typeof(Renderer))]
    public class FlashlightRevealSurface : MonoBehaviour
    {
        [SerializeField] private float maxRevealDistance = 8f;
        [SerializeField] private float fadeInSpeed = 2.5f;
        [SerializeField] private float fadeOutSpeed = 1.5f;
        [SerializeField] [Range(0f, 1f)] private float maxAlpha = 1f;
        [Tooltip("Độ sáng tối thiểu của chữ khi không có đèn (0 = hoàn toàn không thấy)")]
        [SerializeField] [Range(0f, 1f)] private float idleAlpha = 0f;
        [SerializeField] private LayerMask occluderMask = ~0;

        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        private Renderer surfaceRenderer;
        private MaterialPropertyBlock block;
        private Color baseColor = Color.white;
        private FlashlightController flashlight;
        private Light flashlightSpot;
        private float reveal;

        public float RevealAmount => reveal;

        private void Awake()
        {
            surfaceRenderer = GetComponent<Renderer>();
            block = new MaterialPropertyBlock();
            if (surfaceRenderer.sharedMaterial != null && surfaceRenderer.sharedMaterial.HasProperty(BaseColorId))
            {
                baseColor = surfaceRenderer.sharedMaterial.GetColor(BaseColorId);
            }
            reveal = idleAlpha;
            ApplyAlpha();
        }

        private void Update()
        {
            float target = IsLitByFlashlight() ? maxAlpha : idleAlpha;
            float speed = target > reveal ? fadeInSpeed : fadeOutSpeed;
            float next = Mathf.MoveTowards(reveal, target, speed * Time.deltaTime);
            if (!Mathf.Approximately(next, reveal))
            {
                reveal = next;
                ApplyAlpha();
            }
        }

        private bool IsLitByFlashlight()
        {
            if (!ResolveFlashlight()) return false;
            if (!flashlight.IsFlashlightOn || !flashlightSpot.enabled || flashlightSpot.intensity <= 0.05f) return false;

            Vector3 origin = flashlightSpot.transform.position;
            Vector3 target = transform.position;
            Vector3 toTarget = target - origin;
            float distance = toTarget.magnitude;
            if (distance > Mathf.Min(maxRevealDistance, flashlightSpot.range)) return false;

            // Bề mặt phải nằm trong nón sáng của đèn pin
            float angle = Vector3.Angle(flashlightSpot.transform.forward, toTarget);
            if (angle > flashlightSpot.spotAngle * 0.5f) return false;

            // Không bị tường / vật chắn giữa đèn và bề mặt
            if (distance > 0.3f &&
                Physics.Raycast(origin, toTarget / distance, out RaycastHit hit, distance - 0.15f, occluderMask, QueryTriggerInteraction.Ignore))
            {
                Transform board = transform.parent;
                bool hitsBoard = hit.transform == transform || (board != null && hit.transform.IsChildOf(board)) || (board != null && hit.transform == board);
                if (!hitsBoard && !hit.transform.IsChildOf(flashlight.transform.root)) return false;
            }
            return true;
        }

        private bool ResolveFlashlight()
        {
            if (flashlight != null && flashlightSpot != null) return true;
            flashlight = FindFirstObjectByType<FlashlightController>();
            if (flashlight == null) return false;

            flashlightSpot = null;
            foreach (Light l in flashlight.transform.root.GetComponentsInChildren<Light>(true))
            {
                if (l.type == LightType.Spot) { flashlightSpot = l; break; }
            }
            return flashlightSpot != null;
        }

        private void ApplyAlpha()
        {
            surfaceRenderer.GetPropertyBlock(block);
            Color c = baseColor;
            c.a = baseColor.a * reveal;
            block.SetColor(BaseColorId, c);
            surfaceRenderer.SetPropertyBlock(block);
            surfaceRenderer.enabled = reveal > 0.001f;
        }
    }
}
