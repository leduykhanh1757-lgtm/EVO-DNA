using UnityEngine;
using EvoDNA.Systems;
using EvoDNA.UI;

namespace EvoDNA.Interaction
{
    /// <summary>
    /// Tài liệu / Sổ ghi chép / Hồ sơ trên bản đồ (GDD Mục 5.5 & 8.1):
    /// - Bấm [E] để mở đọc toàn văn và tự lưu vào mục "Tài liệu" (không chiếm 9 ô hành trang chính).
    /// - Có thể kích hoạt gợi ý nhiệm vụ khám phá khi đọc lần đầu.
    /// </summary>
    public class DocumentItem : MonoBehaviour, IInteractable
    {
        [Header("Document Info")]
        [SerializeField] private string documentId = "doc_blackwood_note";
        [SerializeField] private string documentTitle = "Sổ Ghi Chép - Tiến Sĩ Henry Blackwood";
        [SerializeField] private Sprite documentPreviewImage;
        [TextArea(5, 12)]
        [SerializeField] private string documentContent =
            "NHẬT KÝ PHÒNG THÍ NGHIỆM SƠ CẤP - TẦNG 1\n\n" +
            "Hệ thống phong tỏa khẩn cấp đã kích hoạt. Cửa từ bên ngoài bị khóa bằng mật mã 5 chữ số.\n" +
            "Ghi chú: Tôi đã viết lại mã mở khóa khẩn cấp (97805) lên tấm bảng trắng trong phòng đề phòng mất điện lưới.\n\n" +
            "Cảnh báo: Không để Kẻ Bò Trườn nghe thấy tiếng chạy. Hãy cúi người [Ctrl], tận dụng tủ sắt / gầm giường để ẩn nấp và kiểm tra kỹ bình hóa chất ở hành lang Tầng 1.";

        [Header("Optional Discovery Quest Hook")]
        [SerializeField] private bool triggerStartRoomQuestOnRead = false;
        [SerializeField] private string customQuestId = "";
        [TextArea(2, 3)]
        [SerializeField] private string customObjectiveText = "";
        [SerializeField] private bool hideWorldObjectAfterRead = false;

        private const string GeneratorMaintenanceDocId = "doc_generator_maintenance_log";
        private const string UpdatedGeneratorMaintenanceContent =
            "NHẬT KÝ BẢO TRÌ — BÀN BẢO VỆ, SẢNH LỄ TÂN TẦNG 1\n\n" +
            "Hệ thống máy phát dự phòng Tầng hầm (B1) đang gặp sự cố nặng: cháy 2 cầu chì và đứt đoạn dây nguồn chính. Chưa khôi phục xong thì toàn bộ thang máy mất điện, không thể lên Tầng 2.\n\n" +
            "Vị trí vật tư sửa chữa đã chuẩn bị:\n" +
            "- 2 Cầu chì máy phát: đặt trên hai kệ sắt trong Kho Nguyên Liệu Tầng 1 (đứng trước quầy lễ tân, đi theo hành lang bên trái, mở cửa trượt đôi đầu tiên phía tay trái).\n" +
            "- Băng dính cách điện: để trong ngăn hở của tủ hồ sơ ngay sát quầy lễ tân Tầng 1.\n\n" +
            "Quy trình khôi phục nguồn điện dưới Tầng hầm:\n" +
            "1. Gắn đủ 2 cầu chì vào hộp cầu chì của máy phát.\n" +
            "2. Dùng băng dính cách điện quấn lại đoạn dây nguồn bị đứt.\n" +
            "3. Nối lại bảng mạch điện trên thân máy phát.\n" +
            "4. Gạt cần khởi động và giữ an toàn trong 3 giây (cảnh báo: tiếng máy phát có thể thu hút quái vật lại gần).";

        private void Awake()
        {
            // Đồng bộ nội dung đầy đủ cho Nhật ký bảo trì máy phát điện Tầng hầm
            if (string.Equals(documentId, GeneratorMaintenanceDocId, System.StringComparison.OrdinalIgnoreCase))
            {
                documentContent = UpdatedGeneratorMaintenanceContent;
            }

            if (documentPreviewImage != null)
            {
                GameHUDManager.RegisterDocumentSprite(documentId, documentPreviewImage);
            }
            else
            {
                documentPreviewImage = GameHUDManager.ResolveDocumentSprite(documentId);
            }
        }

        public void ConfigureDocument(string id, string title, string content, bool triggerStartQuest = false)
        {
            documentId = id;
            documentTitle = title;
            documentContent = content;
            triggerStartRoomQuestOnRead = triggerStartQuest;
        }

        public string GetInteractPrompt()
        {
            return $"[E] Đọc tài liệu: {documentTitle}";
        }

        public void Interact(GameObject interactor)
        {
            Sprite resolvedPreview = documentPreviewImage != null
                ? documentPreviewImage
                : GameHUDManager.ResolveDocumentSprite(documentId);
            if (resolvedPreview != null)
            {
                documentPreviewImage = resolvedPreview;
            }

            InventoryManager inv = null;
            if (interactor != null)
            {
                inv = interactor.GetComponent<InventoryManager>();
                if (inv != null)
                {
                    inv.AddDocument(documentId, documentTitle, documentContent, resolvedPreview);
                }
            }

            if (triggerStartRoomQuestOnRead)
            {
                QuestManager.Instance.OnDiscoveredStartRoomPasscodeLock();
            }
            else if (!string.IsNullOrEmpty(customQuestId) && !string.IsNullOrEmpty(customObjectiveText))
            {
                QuestManager.Instance.ActivateOrUpdateQuest(customQuestId, customObjectiveText);
            }
            else
            {
                QuestManager.Instance.OnDocumentRead(documentId, inv);
            }

            GameHUDManager.Instance.OpenDocumentViewer(documentTitle, documentContent, resolvedPreview);

            if (hideWorldObjectAfterRead)
            {
                gameObject.SetActive(false);
            }
        }
    }
}
