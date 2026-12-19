using UnityEngine;
using UnityEngine.Video;

namespace EvoDNA.Systems
{
    /// <summary>
    /// Danh mục video Cutscene của Evo-DNA, đặt trong Resources/EvoDNA_CutsceneLibrary
    /// để tự động tải được ở cả Unity Editor lẫn bản build mà không cần gán tay trong Scene.
    /// </summary>
    [CreateAssetMenu(fileName = "EvoDNA_CutsceneLibrary", menuName = "Evo-DNA/Cutscene Library")]
    public class CutsceneLibrary : ScriptableObject
    {
        [Header("Cutscene Mở Đầu (sau khi bấm Bắt đầu game)")]
        public VideoClip introCutscene;

        [Header("Cutscene Kết Thúc (mở Cửa Thoát Hiểm sau khi hạ Subject Zero)")]
        public VideoClip endingCutscene;
    }
}
