using UnityEngine;
using EvoDNA.Interaction;

namespace EvoDNA.AI
{
    /// <summary>
    /// Sprint 4: Bẫy Tầng hầm (cầu dao phóng điện, van khí gas) chỉ hoạt động khi Máy phát điện Tầng hầm đã được sửa (CĐ2).
    /// </summary>
    public static class BossTrapPower
    {
        public const string NoPowerNotice = "Không có điện! Hãy sửa Máy phát điện Tầng hầm trước.";

        private static GeneratorController generator;

        public static bool IsPowered
        {
            get
            {
                if (generator == null)
                {
                    generator = Object.FindFirstObjectByType<GeneratorController>(FindObjectsInactive.Include);
                }
                // Không có Máy phát trong Scene thì không chặn bẫy
                return generator == null || generator.PowerRestored;
            }
        }
    }
}
