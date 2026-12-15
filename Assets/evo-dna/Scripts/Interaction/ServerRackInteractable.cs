using UnityEngine;

namespace EvoDNA.Interaction
{
    /// <summary>
    /// Điểm tương tác cho từng Tủ Server (Vàng / Xanh / Đỏ) và Trạm Kích Hoạt Thẻ Từ Cao Cấp (CĐ7).
    /// </summary>
    public class ServerRackInteractable : MonoBehaviour, IInteractable
    {
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");

        [Header("CĐ7 - Vai trò Tủ Server")]
        [SerializeField] private ServerNodeRole nodeRole = ServerNodeRole.YellowStorage;
        [SerializeField] private ServerPuzzleController controller;
        [SerializeField] private Renderer indicatorRenderer;
        [SerializeField] private Light indicatorLight;

        private Material indicatorMatInstance;

        public ServerNodeRole NodeRole => nodeRole;

        public void ConfigureNode(ServerNodeRole role, ServerPuzzleController puzzleController, Renderer ledRend, Light ledLight)
        {
            nodeRole = role;
            controller = puzzleController;
            indicatorRenderer = ledRend;
            indicatorLight = ledLight;
        }

        public void BindController(ServerPuzzleController puzzleController)
        {
            if (controller == null)
            {
                controller = puzzleController;
            }
        }

        private void Awake()
        {
            if (controller == null)
            {
                controller = GetComponentInParent<ServerPuzzleController>();
            }

            if (indicatorRenderer != null && indicatorRenderer.sharedMaterial != null)
            {
                indicatorMatInstance = new Material(indicatorRenderer.sharedMaterial);
                indicatorRenderer.material = indicatorMatInstance;
            }
        }

        private void Start()
        {
            RefreshVisual(isErrorFlash: false);
        }

        private void OnDestroy()
        {
            if (indicatorMatInstance != null)
            {
                Destroy(indicatorMatInstance);
                indicatorMatInstance = null;
            }
        }

        public string GetInteractPrompt()
        {
            if (controller == null)
            {
                controller = GetComponentInParent<ServerPuzzleController>();
            }

            switch (nodeRole)
            {
                case ServerNodeRole.YellowStorage:
                    return controller != null && controller.IsRackAlreadyEnabled(nodeRole)
                        ? "Tủ Server VÀNG (Lưu trữ): ĐÃ BẬT"
                        : "[E] Bật Tủ Server VÀNG (Hệ Thống Lưu Trữ)";
                case ServerNodeRole.BlueNetwork:
                    return controller != null && controller.IsRackAlreadyEnabled(nodeRole)
                        ? "Tủ Server XANH (Mạng): ĐÃ BẬT"
                        : "[E] Bật Tủ Server XANH (Hệ Thống Mạng)";
                case ServerNodeRole.RedAuth:
                    return controller != null && controller.IsRackAlreadyEnabled(nodeRole)
                        ? "Tủ Server ĐỎ (Xác thực): ĐÃ BẬT"
                        : "[E] Bật Tủ Server ĐỎ (Hệ Thống Xác Thực)";
                default:
                    if (controller != null && controller.IsCardActivated)
                        return "Trạm Kích Hoạt: Thẻ Từ Cao Cấp ĐÃ KÍCH HOẠT";
                    if (controller != null && controller.IsActivatingCard)
                        return "Đang kích hoạt Thẻ Từ Cao Cấp...";
                    return "[E] Kích Hoạt Thẻ Từ Cao Cấp (Chờ 5 giây)";
            }
        }

        public void Interact(GameObject interactor)
        {
            if (controller == null)
            {
                controller = GetComponentInParent<ServerPuzzleController>();
            }
            if (controller == null) return;

            controller.HandleRackInteract(nodeRole, transform.position, interactor);
        }

        public void RefreshVisual(bool isErrorFlash)
        {
            Color roleBaseColor = GetRoleColor(nodeRole);
            bool active = controller != null && controller.IsRackAlreadyEnabled(nodeRole);
            bool terminalReady = nodeRole == ServerNodeRole.CardActivatorTerminal && controller != null && controller.IsSequenceSolved;

            Color targetColor;
            float emissionIntensity;

            if (isErrorFlash)
            {
                targetColor = new Color(1.0f, 0.08f, 0.08f, 1f);
                emissionIntensity = 2.2f;
            }
            else if (active)
            {
                targetColor = nodeRole == ServerNodeRole.CardActivatorTerminal
                    ? new Color(0.15f, 1.0f, 0.45f, 1f)
                    : roleBaseColor;
                emissionIntensity = 1.6f;
            }
            else if (terminalReady)
            {
                targetColor = new Color(0.18f, 0.88f, 1.0f, 1f);
                emissionIntensity = 1.2f;
            }
            else
            {
                targetColor = roleBaseColor * 0.28f;
                targetColor.a = 1f;
                emissionIntensity = 0.12f;
            }

            if (indicatorMatInstance != null)
            {
                if (indicatorMatInstance.HasProperty(BaseColorId)) indicatorMatInstance.SetColor(BaseColorId, targetColor);
                if (indicatorMatInstance.HasProperty(ColorId)) indicatorMatInstance.SetColor(ColorId, targetColor);
                if (indicatorMatInstance.HasProperty(EmissionColorId))
                {
                    indicatorMatInstance.EnableKeyword("_EMISSION");
                    indicatorMatInstance.SetColor(EmissionColorId, targetColor * emissionIntensity);
                }
            }

            if (indicatorLight != null)
            {
                indicatorLight.color = targetColor;
                indicatorLight.intensity = isErrorFlash ? 2.4f : (active || terminalReady ? 1.6f : 0.25f);
            }
        }

        private static Color GetRoleColor(ServerNodeRole role)
        {
            switch (role)
            {
                case ServerNodeRole.YellowStorage: return new Color(1.0f, 0.84f, 0.14f, 1f);
                case ServerNodeRole.BlueNetwork: return new Color(0.16f, 0.62f, 1.0f, 1f);
                case ServerNodeRole.RedAuth: return new Color(0.98f, 0.20f, 0.22f, 1f);
                default: return new Color(0.24f, 0.92f, 0.78f, 1f);
            }
        }
    }
}
