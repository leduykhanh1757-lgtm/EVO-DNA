using UnityEngine;

namespace EvoDNA.Combat
{
    /// <summary>
    /// Danh mục mẫu vũ khí cầm tay, đặt trong Resources/EvoDNA_WeaponLibrary
    /// để dao và súng hiện đúng ở cả Unity Editor lẫn bản build mà không cần gán tay trong Scene.
    /// </summary>
    [CreateAssetMenu(fileName = "EvoDNA_WeaponLibrary", menuName = "Evo-DNA/Weapon Library")]
    public class WeaponLibrary : ScriptableObject
    {
        private const string ResourcePath = "EvoDNA_WeaponLibrary";

        [Header("Mẫu vũ khí góc nhìn thứ nhất")]
        public GameObject knifePrefab;
        public GameObject handgunPrefab;

        public static WeaponLibrary Load() => Resources.Load<WeaponLibrary>(ResourcePath);
    }
}
