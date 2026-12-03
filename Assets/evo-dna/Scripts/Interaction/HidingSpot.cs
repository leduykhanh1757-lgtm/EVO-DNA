using UnityEngine;
using EvoDNA.Player;

namespace EvoDNA.Interaction
{
    public enum HidingSpotType
    {
        UnderBedOrTable = 0, // Chui xuống gầm giường / gầm bàn mổ
        InsideLocker = 1,    // Bước vào trong tủ Locker
        InsideTube = 2       // Trốn vào trong buồng ống kính thí nghiệm
    }

    public class HidingSpot : MonoBehaviour, IInteractable
    {
        [Header("Hiding Spot Settings (Giường / Tủ Locker / Ống Thí Nghiệm)")]
        [SerializeField] private string spotName = "Gầm Giường";
        [SerializeField] private HidingSpotType spotType = HidingSpotType.UnderBedOrTable;
        [SerializeField] private float transitionSpeed = 10f;

        private FirstPersonController currentHidingPlayer;
        private Renderer spotRenderer;
        private bool isCombinedLargeMesh;
        private Vector3 savedExitWorldPos;
        private Vector3 targetHideWorldPos;
        private Vector3 lastInteractHitPoint;
        private bool hasValidHitPoint;

        public bool IsPlayerInside => currentHidingPlayer != null;

        private void Awake()
        {
            FirstPersonController fp = FindFirstObjectByType<FirstPersonController>();
            float worldScale = fp != null ? Mathf.Max(0.1f, fp.PlayerWorldScale) : 1f;
            float maxSingleSpotExtent = 3.5f * worldScale;

            spotRenderer = GetComponent<Renderer>();
            if (spotRenderer != null && (spotRenderer.bounds.extents.x > maxSingleSpotExtent || spotRenderer.bounds.extents.z > maxSingleSpotExtent))
            {
                isCombinedLargeMesh = true;
                BoxCollider[] boxes = GetComponents<BoxCollider>();
                for (int i = 0; i < boxes.Length; i++)
                {
                    Destroy(boxes[i]);
                }

                if (GetComponent<MeshCollider>() == null)
                {
                    MeshFilter mf = GetComponent<MeshFilter>();
                    if (mf != null && mf.sharedMesh != null)
                    {
                        MeshCollider mc = gameObject.AddComponent<MeshCollider>();
                        mc.sharedMesh = mf.sharedMesh;
                    }
                }
            }
        }

        public void ConfigureSpot(string newName, bool underBedOrTable)
        {
            spotName = newName;
            spotType = underBedOrTable ? HidingSpotType.UnderBedOrTable : HidingSpotType.InsideLocker;
        }

        public void ConfigureSpot(string newName, HidingSpotType type)
        {
            spotName = newName;
            spotType = type;
        }

        public void SetInteractionHitPoint(Vector3 hitPoint)
        {
            lastInteractHitPoint = hitPoint;
            hasValidHitPoint = true;
        }

        public string GetInteractPrompt()
        {
            return currentHidingPlayer == null
                ? $"[F] Trốn vào {spotName}"
                : $"[F] Ra khỏi {spotName}";
        }

        public void Interact(GameObject interactor)
        {
            if (currentHidingPlayer == null)
            {
                EnterHiding(interactor);
            }
            else
            {
                ExitHiding();
            }
        }

        private void EnterHiding(GameObject interactor)
        {
            if (interactor == null) return;

            FirstPersonController fp = interactor.GetComponent<FirstPersonController>();
            if (fp == null) return;

            savedExitWorldPos = fp.transform.position;
            float scale = Mathf.Max(0.1f, fp.transform.localScale.y);

            if (spotType == HidingSpotType.InsideTube && spotRenderer != null && !isCombinedLargeMesh)
            {
                // Đứng gọn ngay bên trong tâm buồng ống thí nghiệm kính xanh
                Bounds b = spotRenderer.bounds;
                targetHideWorldPos = new Vector3(b.center.x, savedExitWorldPos.y, b.center.z);
            }
            else
            {
                // Tính vị trí ẩn nấp ngay tại điểm người chơi đang nhìn (an toàn cả với Mesh gộp nhiều phòng)
                Vector3 refPoint = hasValidHitPoint
                    ? lastInteractHitPoint
                    : (savedExitWorldPos + fp.transform.forward * (0.85f * scale));

                Vector3 horizontalOffset = refPoint - savedExitWorldPos;
                horizontalOffset.y = 0f;
                float maxStep = 1.15f * scale;
                if (horizontalOffset.magnitude > maxStep)
                {
                    horizontalOffset = horizontalOffset.normalized * maxStep;
                }

                if (spotType == HidingSpotType.UnderBedOrTable)
                {
                    // Chui xuống ngay dưới gầm giường / bàn mổ trước mặt
                    targetHideWorldPos = new Vector3(
                        savedExitWorldPos.x + horizontalOffset.x * 0.75f,
                        savedExitWorldPos.y - (1.05f * scale),
                        savedExitWorldPos.z + horizontalOffset.z * 0.75f
                    );
                }
                else
                {
                    // Bước vào trong tủ Locker ngay trước mặt
                    targetHideWorldPos = new Vector3(
                        savedExitWorldPos.x + horizontalOffset.x * 0.65f,
                        savedExitWorldPos.y,
                        savedExitWorldPos.z + horizontalOffset.z * 0.65f
                    );
                }
            }

            fp.SetHiddenState(true, true);
            currentHidingPlayer = fp;
        }

        public void ExitHiding()
        {
            if (currentHidingPlayer == null) return;

            currentHidingPlayer.transform.position = savedExitWorldPos;
            currentHidingPlayer.SetHiddenState(false, false);
            currentHidingPlayer = null;
        }

        private void Update()
        {
            if (currentHidingPlayer != null)
            {
                currentHidingPlayer.transform.position = Vector3.Lerp(
                    currentHidingPlayer.transform.position,
                    targetHideWorldPos,
                    Time.deltaTime * transitionSpeed
                );
            }
        }
    }
}
