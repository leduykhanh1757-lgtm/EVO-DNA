using UnityEngine;
using EvoDNA.AI;
using EvoDNA.Player;

namespace EvoDNA.Interaction
{
    /// <summary>
    /// Vùng xuất hiện quái: quái được đặt sẵn trong scene ở trạng thái tắt,
    /// khi người chơi bước vào vùng này thì quái mới được bật lên.
    /// Quái đã chết sẽ không bị bật lại (tránh hồi sinh khi tải lại checkpoint).
    /// Trạng thái bật/tắt của quái đã được SaveManager và CheckpointSnapshotManager lưu.
    /// </summary>
    [RequireComponent(typeof(BoxCollider))]
    public class MonsterSpawnTriggerZone : MonoBehaviour
    {
        [Tooltip("Các quái sẽ xuất hiện khi người chơi bước vào vùng này")]
        [SerializeField] private MonsterAI[] monstersToActivate;

        private void Awake()
        {
            BoxCollider bc = GetComponent<BoxCollider>();
            if (bc != null)
            {
                bc.isTrigger = true;
            }
        }

        private void OnTriggerEnter(Collider other)
        {
            if (other == null || monstersToActivate == null) return;

            bool isPlayer = other.CompareTag("Player") || other.GetComponentInParent<FirstPersonController>() != null;
            if (!isPlayer) return;

            for (int i = 0; i < monstersToActivate.Length; i++)
            {
                MonsterAI monster = monstersToActivate[i];
                if (monster == null || monster.IsDead || monster.gameObject.activeSelf) continue;
                monster.gameObject.SetActive(true);
            }
        }
    }
}
