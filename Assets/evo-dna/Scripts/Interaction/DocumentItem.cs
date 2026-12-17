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
            InventoryManager inv = null;
            if (interactor != null)
            {
                inv = interactor.GetComponent<InventoryManager>();
                if (inv != null)
                {
                    inv.AddDocument(documentId, documentTitle, documentContent, documentPreviewImage);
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

            GameHUDManager.Instance.OpenDocumentViewer(documentTitle, documentContent, documentPreviewImage);

            if (hideWorldObjectAfterRead)
            {
                gameObject.SetActive(false);
            }
        }
    }
}
