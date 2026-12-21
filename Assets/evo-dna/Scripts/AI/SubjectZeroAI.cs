using System;
using UnityEngine;
using UnityEngine.AI;
using EvoDNA.Audio;
using EvoDNA.Interaction;
using EvoDNA.Player;
using EvoDNA.Systems;

namespace EvoDNA.AI
{
    /// <summary>
    /// Sprint 4 - Trùm Subject Zero (GDD 4.1).
    /// - Giai đoạn 1: Giáp dày (đạn/dao chỉ gây 10% sát thương). Phải làm choáng (bẫy điện / khí gas / hóa chất)
    ///   để lộ Lõi Ký Sinh đỏ sau lưng, bắn/đâm vào lõi gây x3 sát thương.
    /// - Giai đoạn 2 (&lt; 50% HP): Lõi luôn lộ (vòng ra sau để đánh). Thêm Húc (Charge), Phun axit, Đòn kết liễu cảnh báo 1.5s.
    /// - Đòn vồ: 35 HP + đẩy lùi 2m. Húc: 50 HP + ngã 1.5s. Kết liễu: chết ngay nếu còn trong tầm sau 1.5s cảnh báo.
    /// Vũ khí gọi ReceiveHit(); bẫy gọi ApplyStun().
    /// </summary>
    [RequireComponent(typeof(NavMeshAgent))]
    public class SubjectZeroAI : MonoBehaviour
    {
        [Header("Death Sound")]
        [SerializeField] private AudioClip deathSound;

        public enum BossState
        {
            Dormant = 0,
            Chase = 1,
            Swipe = 2,
            ChargeWindup = 3,
            Charging = 4,
            AcidSpit = 5,
            FinisherWarning = 6,
            Stunned = 7,
            Dead = 8
        }

        private static readonly int SpeedHash = Animator.StringToHash("Speed");
        private static readonly int SwipeAttackHash = Animator.StringToHash("SwipeAttack");
        private static readonly int JumpAttackHash = Animator.StringToHash("JumpAttack");
        private static readonly int IsDeadHash = Animator.StringToHash("IsDead");

        /// <summary>Phát khi Trùm bị hạ (dùng cho Cửa thoát hiểm / Kết thúc ở bước sau).</summary>
        public static event Action OnBossDefeated;

        [Header("Máu & Giai đoạn")]
        [SerializeField] private float maxHealth = 500f;
        [SerializeField, Range(0.1f, 0.9f)] private float phase2HealthRatio = 0.5f;
        [SerializeField] private float bodyArmorPhase1 = 0.28f;
        [SerializeField] private float bodyArmorPhase2 = 0.45f;
        [SerializeField] private float coreDamageMultiplier = 3.5f;

        [Header("Phát hiện & Di chuyển")]
        [SerializeField] private float aggroRadius = 22f;
        [SerializeField] private float chaseSpeed = 3.2f;
        [SerializeField] private float chaseSpeedPhase2 = 4.0f;

        [Header("Đi lang thang khắp Tầng hầm (khi chưa phát hiện người chơi)")]
        [Tooltip("Chỉ chọn điểm đến trên NavMesh cùng tầng với vị trí xuất hiện (lệch độ cao tối đa)")]
        [SerializeField] private float wanderFloorTolerance = 1.5f;
        [SerializeField] private float wanderSpeed = 1.6f;
        [SerializeField] private float wanderIdleMin = 2f;
        [SerializeField] private float wanderIdleMax = 5f;
        [Tooltip("Thời gian đi tối đa thêm ngoài thời gian dự kiến (bị kẹt thì dừng lại chọn điểm khác)")]
        [SerializeField] private float wanderExtraWalkTime = 8f;

        [Header("Đòn Vồ (Swipe)")]
        [SerializeField] private float swipeRange = 2.6f;
        [SerializeField] private float swipeDamage = 25f;
        [SerializeField] private float swipeKnockback = 2f;
        [SerializeField] private float swipeHitDelay = 0.45f;
        [SerializeField] private float swipeRecover = 1.2f;

        [Header("Húc (Charge) - Giai đoạn 2")]
        [SerializeField] private float chargeDamage = 35f;
        [SerializeField] private float chargeKnockdown = 1.5f;
        [SerializeField] private float chargeSpeed = 11f;
        [SerializeField] private float chargeMaxDistance = 14f;
        [SerializeField] private float chargeWindup = 0.8f;
        [SerializeField] private float chargeCooldown = 9f;
        [SerializeField] private float chargeMinRange = 6f;

        [Header("Phun Axit - Giai đoạn 2")]
        [SerializeField] private float acidDamage = 14f;
        [SerializeField] private float acidSpeed = 14f;
        [SerializeField] private float acidCooldown = 7f;
        [SerializeField] private float acidMinRange = 5f;
        [SerializeField] private float acidMaxRange = 16f;

        [Header("Đòn Kết Liễu - Giai đoạn 2")]
        [SerializeField] private float finisherWarning = 2.0f;
        [SerializeField] private float finisherRange = 3.5f;
        [SerializeField] private float finisherCooldown = 15f;

        [Header("Choáng")]
        [SerializeField] private float defaultStunDuration = 6.5f;

        public BossState State => state;
        public bool IsDead => state == BossState.Dead;
        /// <summary>Trùm đã phát hiện / giao chiến với người chơi (tự đặt lại khi Trùm hồi về trạng thái ban đầu).</summary>
        public bool HasEncounteredPlayer => bossEncounterStarted;
        public bool IsPhase2 => currentHealth <= maxHealth * phase2HealthRatio;
        public bool IsCoreExposed => state == BossState.Stunned || (IsPhase2 && state != BossState.Dead);
        public float CurrentHealth => currentHealth;
        public float MaxHealth => maxHealth;

        private NavMeshAgent agent;
        private Animator animator;
        private Transform player;
        private PlayerHealth playerHealth;
        private FirstPersonController playerController;
        private DNAAbilitySystem playerAbility;

        private BossState state = BossState.Dormant;
        private float currentHealth;
        private float stateTimer;
        private bool attackResolved;
        private float stunEndTime;
        private float nextChargeTime;
        private float nextAcidTime;
        private float nextFinisherTime;
        private Vector3 chargeDirection;
        private float chargeTravelled;
        private Vector3 lastKnownPlayerPos;
        private bool hasLastKnownPlayerPos;
        private float lostSightTimer;
        private bool bossEncounterStarted;

        private Vector3 spawnPosition;
        private Quaternion spawnRotation;
        private bool spawnCaptured;

        private bool isWandering;
        private float wanderStartTime;
        private float nextWanderTime;
        private float wanderMaxWalkTime;
        private NavMeshPath wanderPath;
        private Vector3[] wanderTriangleCenters;
        private readonly Collider[] nearbyDoorCols = new Collider[16];
        private float doorCheckTimer;
        private float nextRepathTime;

        private GameObject coreObject;
        private Collider coreCollider;
        private Renderer coreRenderer;
        private Transform coreVisual;
        private Transform coreSpineLow;
        private Transform coreSpine;
        private Transform coreNeck;
        // Mặt lưng cách xương Spine2 ~0.11 (ở tỉ lệ 1) trong mọi tư thế -> tâm lõi nhô ra một chút, phần còn lại chìm trong lưng
        private const float CoreBackOffset = 0.16f;
        private Renderer[] bodyRenderers;
        private readonly RaycastHit[] floorHits = new RaycastHit[8];
        private float deadFloorY;
        private bool hasDeadFloorY;

        private void Awake()
        {
            ApplyBalancedBossStats();
            agent = GetComponent<NavMeshAgent>();
            animator = GetComponentInChildren<Animator>();
            if (animator != null) animator.applyRootMotion = false;
            CaptureSpawn();
            BuildCore();
            bodyRenderers = GetComponentsInChildren<Renderer>(true);
        }

        // Chuẩn hóa chỉ số cân bằng độ khó ngay cả khi Scene cũ đang serialize chỉ số Boss quá trâu
        private void ApplyBalancedBossStats()
        {
            maxHealth = 500f;
            bodyArmorPhase1 = Mathf.Max(bodyArmorPhase1, 0.28f);
            bodyArmorPhase2 = Mathf.Max(bodyArmorPhase2, 0.45f);
            coreDamageMultiplier = Mathf.Max(coreDamageMultiplier, 3.5f);
            chaseSpeed = Mathf.Min(chaseSpeed, 3.2f);
            chaseSpeedPhase2 = Mathf.Min(chaseSpeedPhase2, 4.0f);
            swipeDamage = Mathf.Min(swipeDamage, 25f);
            chargeDamage = Mathf.Min(chargeDamage, 35f);
            acidDamage = Mathf.Min(acidDamage, 14f);
            chargeCooldown = Mathf.Max(chargeCooldown, 9f);
            acidCooldown = Mathf.Max(acidCooldown, 7f);
            finisherWarning = Mathf.Max(finisherWarning, 2.0f);
            defaultStunDuration = Mathf.Max(defaultStunDuration, 6.5f);
        }

        private void OnEnable()
        {
            GameEvents.OnPlayerRespawned += HandlePlayerRespawned;
            ResetBoss();
        }

        private void OnDisable()
        {
            GameEvents.OnPlayerRespawned -= HandlePlayerRespawned;
            if (AudioManager.HasInstance) AudioManager.Instance.SetBossMusic(false);
        }

        private void CaptureSpawn()
        {
            if (spawnCaptured) return;
            spawnPosition = transform.position;
            spawnRotation = transform.rotation;
            spawnCaptured = true;
        }

        /// <summary>Đưa Trùm về trạng thái ban đầu (đủ máu, đứng ở vị trí xuất hiện, chưa phát hiện người chơi).</summary>
        public void ResetBoss()
        {
            CaptureSpawn();
            currentHealth = maxHealth;
            state = BossState.Dormant;
            stateTimer = 0f;
            stunEndTime = 0f;
            nextChargeTime = 0f;
            nextAcidTime = 0f;
            nextFinisherTime = 0f;
            isWandering = false;
            nextWanderTime = Time.time + UnityEngine.Random.Range(wanderIdleMin, wanderIdleMax);
            hasLastKnownPlayerPos = false;
            lostSightTimer = 0f;
            bossEncounterStarted = false;
            hasDeadFloorY = false;

            if (agent != null)
            {
                agent.enabled = true;
                if (agent.isOnNavMesh)
                {
                    agent.Warp(spawnPosition);
                    agent.ResetPath();
                    agent.isStopped = true;
                }
                else
                {
                    transform.position = spawnPosition;
                }
            }
            transform.rotation = spawnRotation;

            if (animator != null)
            {
                if (animator.GetBool(IsDeadHash)) animator.Rebind(); // Sống lại: thoát hẳn khỏi trạng thái chết của Animator
                animator.speed = 1f;
                animator.SetBool(IsDeadHash, false);
                animator.SetFloat(SpeedHash, 0f);
            }

            foreach (Collider c in GetComponents<Collider>()) c.enabled = true;
            RefreshCoreVisual();
            if (AudioManager.HasInstance) AudioManager.Instance.SetBossMusic(false);
        }

        private void HandlePlayerRespawned()
        {
            // Chết trong trận Trùm -> hồi sinh ở Checkpoint -> Trùm hồi đầy máu và chờ ở vị trí xuất hiện.
            // Trùm đã chết nhưng Checkpoint được tải lại là lúc CHƯA hạ Trùm (người chơi chết ngay sau khi hạ Trùm,
            // trước khi kịp lưu CP8) -> Trùm phải sống lại, nếu không Cửa Thoát Hiểm sẽ bị khóa vĩnh viễn.
            if (state != BossState.Dead || !DoorController.IsSubjectZeroDefeated) ResetBoss();
        }

        private bool EnsurePlayer()
        {
            if (player != null)
            {
                if (playerAbility == null && playerController != null)
                    playerAbility = playerController.GetComponent<DNAAbilitySystem>();
                return true;
            }
            playerController = FindFirstObjectByType<FirstPersonController>();
            if (playerController == null) return false;
            player = playerController.transform;
            playerHealth = playerController.GetComponent<PlayerHealth>();
            playerAbility = playerController.GetComponent<DNAAbilitySystem>();
            return true;
        }

        private bool IsPlayerConcealed()
        {
            return (playerAbility != null && playerAbility.IsCloaked) ||
                   (playerController != null && playerController.IsHidden) ||
                   // Người chơi trong cabin thang máy đã đóng cửa -> Trùm không thấy / không với tới được
                   (player != null && ElevatorController.IsPlayerSafeInsideElevator(player.position));
        }

        private void Update()
        {
            if (state == BossState.Dead || GameFlowManager.IsGameplayBlocked) return;
            if (!EnsurePlayer()) return;

            if (playerHealth != null && playerHealth.IsDead)
            {
                StopAgent();
                SetAnimSpeed(0f);
                return;
            }

            stateTimer += Time.deltaTime;
            Vector3 toPlayer = player.position - transform.position;
            toPlayer.y = 0f;
            float dist = toPlayer.magnitude;

            switch (state)
            {
                case BossState.Dormant: UpdateDormant(dist); break;
                case BossState.Chase: UpdateChase(dist); break;
                case BossState.Swipe: UpdateSwipe(dist); break;
                case BossState.ChargeWindup: UpdateChargeWindup(); break;
                case BossState.Charging: UpdateCharging(); break;
                case BossState.AcidSpit: UpdateAcidSpit(); break;
                case BossState.FinisherWarning: UpdateFinisher(dist); break;
                case BossState.Stunned: UpdateStunned(); break;
            }
        }

        // ---------------- Trạng thái ----------------

        private void UpdateDormant(float dist)
        {
            // Chỉ phát hiện người chơi cùng tầng và KHÔNG đang tàng hình / ẩn nấp
            bool sameFloor = Mathf.Abs(player.position.y - transform.position.y) < 3f;
            if (!IsPlayerConcealed() && dist <= aggroRadius && sameFloor)
            {
                isWandering = false;
                lastKnownPlayerPos = player.position;
                hasLastKnownPlayerPos = true;
                lostSightTimer = 0f;
                if (!bossEncounterStarted)
                {
                    bossEncounterStarted = true;
                    Roar();
                    ShakeOnFirstEncounter();
                    if (AudioManager.HasInstance) AudioManager.Instance.SetBossMusic(true);
                }
                EnterState(BossState.Chase);
                return;
            }

            UpdateWander();
        }

        /// <summary>Chưa phát hiện người chơi: đi chậm lang thang khắp Tầng hầm, nghỉ vài giây giữa mỗi lượt.</summary>
        private void UpdateWander()
        {
            if (agent == null || !agent.isActiveAndEnabled || !agent.isOnNavMesh)
            {
                SetAnimSpeed(0f);
                return;
            }

            if (isWandering)
            {
                bool arrived = !agent.pathPending && agent.remainingDistance <= agent.stoppingDistance + 0.3f;
                bool stuck = Time.time - wanderStartTime > wanderMaxWalkTime;
                if (arrived || stuck)
                {
                    isWandering = false;
                    StopAgent();
                    SetAnimSpeed(0f);
                    nextWanderTime = Time.time + UnityEngine.Random.Range(wanderIdleMin, wanderIdleMax);
                }
                else
                {
                    SetAnimSpeed(0.5f);
                    TryOpenNearbyDoors();
                }
                return;
            }

            StopAgent();
            SetAnimSpeed(0f);
            if (Time.time < nextWanderTime) return;

            if (TryPickWanderPoint(out Vector3 target))
            {
                agent.speed = wanderSpeed;
                agent.isStopped = false;
                agent.SetDestination(target);
                isWandering = true;
                wanderStartTime = Time.time;
            }
            else
            {
                nextWanderTime = Time.time + 1f;
            }
        }

        private bool TryPickWanderPoint(out Vector3 point)
        {
            point = transform.position;
            if (wanderTriangleCenters == null) BuildWanderPoints();
            if (wanderPath == null) wanderPath = new NavMeshPath();
            if (wanderTriangleCenters.Length == 0) return false;

            for (int attempt = 0; attempt < 8; attempt++)
            {
                Vector3 candidate = wanderTriangleCenters[UnityEngine.Random.Range(0, wanderTriangleCenters.Length)];
                if (!NavMesh.SamplePosition(candidate, out NavMeshHit hit, 1f, NavMesh.AllAreas)) continue;
                if ((hit.position - transform.position).sqrMagnitude < 25f) continue;
                if (!NavMesh.CalculatePath(transform.position, hit.position, NavMesh.AllAreas, wanderPath)) continue;
                if (wanderPath.status == NavMeshPathStatus.PathInvalid || wanderPath.corners.Length == 0) continue;
                // Đường bị cửa đóng chặn (NavMesh bị khoét ở cửa): vẫn đi được nếu điểm cuối là một cửa Trùm tự mở được
                if (wanderPath.status == NavMeshPathStatus.PathPartial &&
                    !IsOpenableDoorNear(wanderPath.corners[wanderPath.corners.Length - 1], 3f)) continue;

                float length = 0f;
                for (int i = 1; i < wanderPath.corners.Length; i++) length += Vector3.Distance(wanderPath.corners[i - 1], wanderPath.corners[i]);
                length = Mathf.Max(length, Vector3.Distance(transform.position, hit.position) * 1.5f);
                wanderMaxWalkTime = length / Mathf.Max(0.5f, wanderSpeed) + wanderExtraWalkTime;
                point = hit.position;
                return true;
            }
            return false;
        }

        /// <summary>GDD Bảng 8.12: Trùm cũng mở được cửa thường (không mở được cửa khóa / Cửa Thoát Hiểm) khi đi tới sát cửa.</summary>
        private void TryOpenNearbyDoors()
        {
            doorCheckTimer -= Time.deltaTime;
            if (doorCheckTimer > 0f) return;
            doorCheckTimer = 0.3f;

            Vector3 checkPos = transform.position + transform.forward * 0.8f + Vector3.up;
            int count = Physics.OverlapSphereNonAlloc(checkPos, 2.2f, nearbyDoorCols, ~0, QueryTriggerInteraction.Collide);
            for (int i = 0; i < count; i++)
            {
                if (nearbyDoorCols[i] == null) continue;
                DoorController door = nearbyDoorCols[i].GetComponentInParent<DoorController>();
                if (door != null && !door.IsOpen && !door.IsLockedForMonster)
                {
                    door.TryOpenByMonster();
                }
            }
        }

        private bool IsOpenableDoorNear(Vector3 pos, float radius)
        {
            int count = Physics.OverlapSphereNonAlloc(pos + Vector3.up, radius, nearbyDoorCols, ~0, QueryTriggerInteraction.Collide);
            for (int i = 0; i < count; i++)
            {
                if (nearbyDoorCols[i] == null) continue;
                DoorController door = nearbyDoorCols[i].GetComponentInParent<DoorController>();
                if (door != null && !door.IsLockedForMonster) return true;
            }
            return false;
        }

        /// <summary>Lấy tâm các tam giác NavMesh nằm cùng tầng với Trùm (toàn bộ sàn Tầng hầm) làm điểm đi lang thang.</summary>
        private void BuildWanderPoints()
        {
            CaptureSpawn();
            NavMeshTriangulation tri = NavMesh.CalculateTriangulation();
            var centers = new System.Collections.Generic.List<Vector3>();
            for (int i = 0; i + 2 < tri.indices.Length; i += 3)
            {
                Vector3 a = tri.vertices[tri.indices[i]];
                Vector3 b = tri.vertices[tri.indices[i + 1]];
                Vector3 c = tri.vertices[tri.indices[i + 2]];
                Vector3 center = (a + b + c) / 3f;
                if (Mathf.Abs(center.y - spawnPosition.y) > wanderFloorTolerance) continue;
                // Bỏ tam giác quá nhỏ (góc tường, khe hẹp)
                if (Vector3.Cross(b - a, c - a).magnitude * 0.5f < 0.5f) continue;
                centers.Add(center);
            }
            wanderTriangleCenters = centers.ToArray();
        }

        private void UpdateChase(float dist)
        {
            // Người chơi đang tàng hình hoặc ẩn nấp -> Trùm mất dấu, chỉ đi dò tới vị trí nhìn thấy cuối rồi quay lại lang thang
            if (IsPlayerConcealed())
            {
                UpdateLostSightSearch();
                return;
            }

            lastKnownPlayerPos = player.position;
            hasLastKnownPlayerPos = true;
            lostSightTimer = 0f;

            FacePlayer(6f);
            TryOpenNearbyDoors();

            if (IsPhase2)
            {
                bool playerDown = playerController != null && playerController.IsKnockedDown;
                if (Time.time >= nextFinisherTime && dist <= finisherRange && !playerDown)
                {
                    BeginFinisher();
                    return;
                }
                if (Time.time >= nextChargeTime && dist >= chargeMinRange && dist <= chargeMaxDistance)
                {
                    BeginChargeWindup();
                    return;
                }
                if (Time.time >= nextAcidTime && dist >= acidMinRange && dist <= acidMaxRange && HasLineOfSight())
                {
                    BeginAcidSpit();
                    return;
                }
            }

            if (dist <= swipeRange)
            {
                BeginSwipe();
                return;
            }

            float speed = IsPhase2 ? chaseSpeedPhase2 : chaseSpeed;
            if (agent != null && agent.isActiveAndEnabled && agent.isOnNavMesh)
            {
                agent.speed = speed;
                agent.isStopped = false;
                // Không tính lại đường mỗi khung hình: đường dài (qua nhiều cửa) cần vài khung hình để tính xong
                bool targetMoved = (agent.destination - player.position).sqrMagnitude > 0.36f;
                if (!agent.pathPending && (Time.time >= nextRepathTime || !agent.hasPath) && targetMoved)
                {
                    agent.SetDestination(player.position);
                    nextRepathTime = Time.time + 0.25f;
                }
            }
            // Ngưỡng chuyển Walk -> Run trong AC_SubjectZero_Quai2 là Speed > 0.75: luôn chạy khi truy đuổi cả 2 giai đoạn
            if (animator != null) animator.speed = IsPhase2 ? 1.18f : 1.0f;
            SetAnimSpeed(1.0f);
        }

        private void UpdateLostSightSearch()
        {
            lostSightTimer += Time.deltaTime;
            if (animator != null) animator.speed = 1f;

            if (hasLastKnownPlayerPos && agent != null && agent.isActiveAndEnabled && agent.isOnNavMesh)
            {
                agent.speed = wanderSpeed;
                agent.isStopped = false;
                if (!agent.pathPending && (!agent.hasPath || (agent.destination - lastKnownPlayerPos).sqrMagnitude > 0.5f))
                {
                    agent.SetDestination(lastKnownPlayerPos);
                }

                TryOpenNearbyDoors();
                SetAnimSpeed(0.5f);

                Vector3 toLast = lastKnownPlayerPos - transform.position;
                toLast.y = 0f;
                bool reachedLast = toLast.sqrMagnitude <= 2.25f || (!agent.pathPending && agent.remainingDistance <= agent.stoppingDistance + 0.4f);
                if (!reachedLast && lostSightTimer < 3.2f)
                {
                    return;
                }
            }

            hasLastKnownPlayerPos = false;
            isWandering = false;
            nextWanderTime = Time.time + 0.8f;
            StopAgent();
            SetAnimSpeed(0f);
            EnterState(BossState.Dormant);
        }

        private void BeginSwipe()
        {
            StopAgent();
            SetAnimSpeed(0f);
            attackResolved = false;
            if (animator != null) animator.SetTrigger(SwipeAttackHash);
            if (AudioManager.HasInstance) AudioManager.Instance.PlayMonsterAttack(transform.position);
            EnterState(BossState.Swipe);
        }

        private void UpdateSwipe(float dist)
        {
            if (!attackResolved && !IsPlayerConcealed()) FacePlayer(8f);

            if (!attackResolved && stateTimer >= swipeHitDelay)
            {
                attackResolved = true;
                if (!IsPlayerConcealed() && dist <= swipeRange * 1.2f && IsPlayerInFront(0.2f) && HasLineOfSight())
                {
                    DamagePlayer(swipeDamage);
                    if (playerController != null)
                    {
                        playerController.ApplyKnockback(PlayerPushDirection(), swipeKnockback, 0.25f);
                        playerController.TriggerCameraShake(0.3f, 0.12f);
                    }
                }
            }

            if (stateTimer >= swipeHitDelay + swipeRecover) EnterState(BossState.Chase);
        }

        private void BeginChargeWindup()
        {
            StopAgent();
            SetAnimSpeed(0f);
            nextChargeTime = Time.time + chargeCooldown;
            Roar();
            EnterState(BossState.ChargeWindup);
        }

        private void UpdateChargeWindup()
        {
            if (!IsPlayerConcealed()) FacePlayer(10f);
            if (stateTimer < chargeWindup) return;

            if (IsPlayerConcealed())
            {
                EnterState(BossState.Chase);
                return;
            }

            chargeDirection = player.position - transform.position;
            chargeDirection.y = 0f;
            chargeDirection = chargeDirection.sqrMagnitude > 0.01f ? chargeDirection.normalized : transform.forward;
            chargeTravelled = 0f;
            attackResolved = false;
            if (animator != null)
            {
                animator.speed = 1.35f;
                animator.SetTrigger(JumpAttackHash);
            }
            SetAnimSpeed(1f);
            EnterState(BossState.Charging);
        }

        private void UpdateCharging()
        {
            float step = chargeSpeed * Time.deltaTime;
            Vector3 next = transform.position + chargeDirection * step;

            // Dừng khi gặp tường / hết NavMesh
            bool blocked = agent != null && agent.isOnNavMesh && agent.Raycast(next, out NavMeshHit _);
            if (!blocked && agent != null && agent.isOnNavMesh) agent.Move(chargeDirection * step);
            chargeTravelled += step;
            transform.rotation = Quaternion.LookRotation(chargeDirection);

            if (!attackResolved && !IsPlayerConcealed())
            {
                Vector3 toPlayer = player.position - transform.position;
                toPlayer.y = 0f;
                if (toPlayer.magnitude <= 1.9f && HasLineOfSight())
                {
                    attackResolved = true;
                    DamagePlayer(chargeDamage);
                    // Cho người chơi thời gian đứng dậy và chạy trước khi có thể bị kết liễu
                    nextFinisherTime = Mathf.Max(nextFinisherTime, Time.time + chargeKnockdown + 4f);
                    if (playerController != null)
                    {
                        playerController.ApplyKnockback(chargeDirection, 2.5f, 0.3f);
                        playerController.ApplyKnockdown(chargeKnockdown);
                        playerController.TriggerCameraShake(0.5f, 0.2f);
                    }
                }
            }

            if (blocked || attackResolved || chargeTravelled >= chargeMaxDistance)
            {
                SetAnimSpeed(0f);
                EnterState(BossState.Swipe);
                attackResolved = true; // chỉ dùng thời gian hồi của Swipe, không đánh thêm
                stateTimer = swipeHitDelay; // hồi 1.2s sau cú húc
            }
        }

        private void BeginAcidSpit()
        {
            StopAgent();
            SetAnimSpeed(0f);
            nextAcidTime = Time.time + acidCooldown;
            attackResolved = false;
            if (animator != null) animator.SetTrigger(SwipeAttackHash);
            EnterState(BossState.AcidSpit);
        }

        private void UpdateAcidSpit()
        {
            if (!IsPlayerConcealed()) FacePlayer(10f);
            if (!attackResolved && stateTimer >= 0.5f)
            {
                attackResolved = true;
                SpawnAcidProjectile();
            }
            if (stateTimer >= 1.3f) EnterState(BossState.Chase);
        }

        private void BeginFinisher()
        {
            StopAgent();
            SetAnimSpeed(0f);
            nextFinisherTime = Time.time + finisherCooldown;
            attackResolved = false;
            Roar();
            if (playerController != null) playerController.TriggerCameraShake(finisherWarning, 0.06f);
            if (EvoDNA.UI.GameHUDManager.HasInstance)
            {
                EvoDNA.UI.GameHUDManager.Instance.ShowNotification("SUBJECT ZERO CHUẨN BỊ KẾT LIỄU! TRÁNH XA NGAY!", finisherWarning);
            }
            EnterState(BossState.FinisherWarning);
        }

        private void UpdateFinisher(float dist)
        {
            if (!attackResolved && !IsPlayerConcealed()) FacePlayer(4f);

            if (!attackResolved && stateTimer >= finisherWarning)
            {
                attackResolved = true;
                if (animator != null) animator.SetTrigger(SwipeAttackHash);
                if (AudioManager.HasInstance) AudioManager.Instance.PlayMonsterAttack(transform.position);
                if (!IsPlayerConcealed() && dist <= finisherRange && IsPlayerInFront(0.3f) && HasLineOfSight() && playerHealth != null)
                {
                    playerHealth.TakeDamage(9999f, ignoreInvulnerability: true);
                }
            }

            if (stateTimer >= finisherWarning + 1.2f) EnterState(BossState.Chase);
        }

        private void UpdateStunned()
        {
            StopAgent();
            SetAnimSpeed(0f);
            if (Time.time >= stunEndTime)
            {
                if (animator != null) animator.speed = 1f;
                EnterState(BossState.Chase);
                RefreshCoreVisual();
            }
        }

        // ---------------- API cho Vũ khí & Bẫy ----------------

        /// <summary>Làm choáng Trùm (bẫy điện / khí gas / hóa chất). Trong lúc choáng, Lõi Ký Sinh lộ ra.</summary>
        public void ApplyStun(float duration = -1f)
        {
            if (state == BossState.Dead) return;
            float d = duration > 0f ? Mathf.Max(duration, defaultStunDuration) : defaultStunDuration;
            stunEndTime = Mathf.Max(stunEndTime, Time.time + d);

            if (state == BossState.Dormant && AudioManager.HasInstance) AudioManager.Instance.SetBossMusic(true);
            StopAgent();
            SetAnimSpeed(0f);
            if (animator != null) animator.speed = 0.25f;
            EnterState(BossState.Stunned);
            RefreshCoreVisual();

            if (EvoDNA.UI.GameHUDManager.HasInstance)
            {
                EvoDNA.UI.GameHUDManager.Instance.ShowNotification("Subject Zero bị choáng! Lõi ký sinh đỏ sau lưng đã lộ - tấn công ngay!", 2.5f);
            }
        }

        /// <summary>
        /// GDD Phase 2 - "Xả áp suất để kết liễu": Trùm đứng trong vùng nổ khi xả áp bồn khí gas.
        /// Máu còn ≤ killHealthRatio -> bị kết liễu ngay. Ngược lại mất damageRatio máu tối đa (xuyên giáp) và bị choáng.
        /// Chỉ có tác dụng ở Giai đoạn 2. Trả về true nếu Trùm bị kết liễu.
        /// </summary>
        public bool ApplyPressureBlast(float damageRatio, float killHealthRatio, float stunDuration)
        {
            if (state == BossState.Dead || !IsPhase2) return false;

            if (currentHealth <= maxHealth * killHealthRatio)
            {
                currentHealth = 0f;
                if (EvoDNA.UI.GameHUDManager.HasInstance)
                {
                    EvoDNA.UI.GameHUDManager.Instance.ShowNotification("XẢ ÁP SUẤT! Luồng khí nén xé toạc Lõi Ký Sinh - SUBJECT ZERO BỊ KẾT LIỄU!", 3f);
                }
                Die();
                return true;
            }

            float dmg = maxHealth * damageRatio;
            currentHealth = Mathf.Max(0f, currentHealth - dmg);
            if (currentHealth <= 0f)
            {
                Die();
                return true;
            }

            ApplyStun(stunDuration);
            if (EvoDNA.UI.GameHUDManager.HasInstance)
            {
                EvoDNA.UI.GameHUDManager.Instance.ShowNotification(
                    $"XẢ ÁP SUẤT! Subject Zero lãnh trọn luồng khí nén (-{Mathf.RoundToInt(dmg)} HP). Làm nó yếu hơn rồi xả áp lần nữa để kết liễu!", 3f);
            }
            return false;
        }


        /// <summary>Nhận đòn từ vũ khí. Trả về sát thương thực nhận.</summary>
        public float ReceiveHit(
            float damage,
            Collider hitCollider,
            Vector3? hitPoint = null,
            Vector3? attackerPos = null,
            bool armorPiercing = false)
        {
            if (state == BossState.Dead || damage <= 0f) return 0f;

            bool hitCore = IsCoreHit(hitCollider, hitPoint, attackerPos);
            float armor = IsPhase2 ? bodyArmorPhase2 : bodyArmorPhase1;
            float finalDamage;
            if (armorPiercing)
            {
                finalDamage = hitCore ? damage * 4.5f : damage * 2.6f;
            }
            else
            {
                finalDamage = hitCore ? damage * coreDamageMultiplier : damage * armor;
            }

            bool wasPhase2 = IsPhase2;
            currentHealth = Mathf.Max(0f, currentHealth - finalDamage);

            if (state == BossState.Dormant)
            {
                bossEncounterStarted = true;
                if (player != null)
                {
                    lastKnownPlayerPos = player.position;
                    hasLastKnownPlayerPos = true;
                }
                Roar();
                ShakeOnFirstEncounter();
                if (AudioManager.HasInstance) AudioManager.Instance.SetBossMusic(true);
                EnterState(BossState.Chase);
            }

            if (EvoDNA.UI.GameHUDManager.HasInstance)
            {
                string msg;
                if (armorPiercing && hitCore)
                    msg = $"ĐẠN XUYÊN GIÁP TRÚNG LÕI KÝ SINH! (-{Mathf.RoundToInt(finalDamage)} HP)";
                else if (armorPiercing)
                    msg = $"ĐẠN XUYÊN GIÁP! (-{Mathf.RoundToInt(finalDamage)} HP)";
                else if (hitCore)
                    msg = $"TRÚNG LÕI KÝ SINH! (-{Mathf.RoundToInt(finalDamage)} HP)";
                else
                    msg = $"Giáp dày (-{Mathf.RoundToInt(finalDamage)} HP) - Nhắm lõi đỏ sau lưng hoặc hấp thụ Đạn Xuyên Giáp từ quái đệ!";
                EvoDNA.UI.GameHUDManager.Instance.ShowNotification(msg, 1.8f);
            }

            if (currentHealth <= 0f)
            {
                Die();
            }
            else if (!wasPhase2 && IsPhase2)
            {
                // Vào Giai đoạn 2: các đòn mới có thời gian chờ ban đầu, không tung ngay lập tức
                nextChargeTime = Time.time + 3f;
                nextAcidTime = Time.time + 1.5f;
                nextFinisherTime = Time.time + 8f;
                Roar();
                RefreshCoreVisual();
                if (EvoDNA.UI.GameHUDManager.HasInstance)
                {
                    EvoDNA.UI.GameHUDManager.Instance.ShowNotification("SUBJECT ZERO NỔI ĐIÊN! Lõi luôn lộ - vòng ra sau lưng để tấn công!", 3f);
                }
            }

            return finalDamage;
        }

        private void Die()
        {
            state = BossState.Dead;
            StopAgent();
            if (agent != null) agent.enabled = false;
            hasDeadFloorY = TrySampleFloorY(transform.position, out deadFloorY);
            corpseBoundsCorrection = 0f;
            corpseCalibrateTimer = 0f;
            corpseCalibrateUntil = Time.time + 4f;

            if (bodyRenderers != null)
            {
                for (int i = 0; i < bodyRenderers.Length; i++)
                {
                    if (bodyRenderers[i] is SkinnedMeshRenderer smr)
                    {
                        smr.updateWhenOffscreen = true;
                    }
                }
            }

            if (animator != null)
            {
                animator.speed = 1f;
                animator.SetFloat(SpeedHash, 0f);
                animator.SetBool(IsDeadHash, true);
            }
            foreach (Collider c in GetComponents<Collider>()) c.enabled = false;
            RefreshCoreVisual();

            if (AudioManager.HasInstance)
            {
                if (deathSound != null)
                {
                    AudioManager.Instance.Play3D(deathSound, transform.position, 0.88f, 2.0f, 26f, 0.95f, 1.05f);
                }
                AudioManager.Instance.SetBossMusic(false);
            }
            if (EvoDNA.UI.GameHUDManager.HasInstance)
            {
                EvoDNA.UI.GameHUDManager.Instance.ShowNotification("SUBJECT ZERO ĐÃ BỊ HẠ! Hãy tới Cửa Thoát Hiểm chính.", 4f);
            }
            OnBossDefeated?.Invoke();
        }

        private void LateUpdate()
        {
            if (state == BossState.Dead)
            {
                AlignDeadCorpseToFloor();
                return;
            }
            UpdateCoreVisual();
        }

        private float corpseBoundsCorrection;
        private float corpseCalibrateTimer;
        private float corpseCalibrateUntil = -1f;

        private void AlignDeadCorpseToFloor()
        {
            if (!hasDeadFloorY)
            {
                hasDeadFloorY = TrySampleFloorY(transform.position, out deadFloorY);
                if (!hasDeadFloorY) return;
            }

            float lowestMeshY = float.MaxValue;
            if (CorpseFloorUtility.TryGetBoundsMinY(bodyRenderers, coreRenderer, out float boundsMinY))
            {
                // Trong lúc hoạt ảnh ngã đang chạy: định kỳ đo điểm thấp nhất thật của thân để bù sai lệch của khung bao,
                // tránh xác boss bị lơ lửng phía trên sàn
                if (Time.time <= corpseCalibrateUntil)
                {
                    corpseCalibrateTimer -= Time.deltaTime;
                    if (corpseCalibrateTimer <= 0f)
                    {
                        corpseCalibrateTimer = 0.25f;
                        if (CorpseFloorUtility.TryGetBodyBottomY(bodyRenderers, coreRenderer, out float realLowestY))
                        {
                            corpseBoundsCorrection = realLowestY - boundsMinY;
                        }
                    }
                }
                lowestMeshY = boundsMinY + corpseBoundsCorrection;
            }

            Vector3 pos = transform.position;
            if (lowestMeshY < float.MaxValue)
            {
                float targetBottomY = deadFloorY + 0.01f;
                pos.y += (targetBottomY - lowestMeshY);
            }
            else
            {
                pos.y = deadFloorY;
            }
            transform.position = pos;
        }

        private bool TrySampleFloorY(Vector3 worldPos, out float floorY)
        {
            floorY = worldPos.y;
            float scale = Mathf.Max(0.1f, transform.localScale.y);
            Vector3 origin = worldPos + Vector3.up * (1.2f * scale);
            float maxDist = 4.5f * scale;
            int hitCount = Physics.RaycastNonAlloc(origin, Vector3.down, floorHits, maxDist, ~0, QueryTriggerInteraction.Ignore);

            float bestY = float.MinValue;
            bool found = false;
            for (int i = 0; i < hitCount; i++)
            {
                RaycastHit h = floorHits[i];
                if (h.collider == null || h.transform == transform || h.transform.IsChildOf(transform)) continue;
                if (h.normal.y < 0.5f) continue;
                if (h.point.y > bestY)
                {
                    bestY = h.point.y;
                    found = true;
                }
            }

            if (found)
            {
                floorY = bestY;
                return true;
            }

            if (NavMesh.SamplePosition(worldPos, out NavMeshHit navHit, 2.5f * scale, NavMesh.AllAreas))
            {
                floorY = navHit.position.y;
                return true;
            }
            return false;
        }

        // ---------------- Tiện ích ----------------

        private void EnterState(BossState next)
        {
            state = next;
            stateTimer = 0f;
            if (animator != null && next != BossState.Stunned && next != BossState.Charging)
            {
                animator.speed = 1f;
            }
        }

        private void StopAgent()
        {
            if (agent != null && agent.isActiveAndEnabled && agent.isOnNavMesh)
            {
                agent.isStopped = true;
                agent.velocity = Vector3.zero;
            }
        }

        private void SetAnimSpeed(float v)
        {
            if (animator != null) animator.SetFloat(SpeedHash, v);
        }

        private void FacePlayer(float turnSpeed)
        {
            Vector3 dir = player.position - transform.position;
            dir.y = 0f;
            if (dir.sqrMagnitude < 0.001f) return;
            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(dir), Time.deltaTime * turnSpeed);
        }

        private bool IsPlayerInFront(float minDot)
        {
            Vector3 dir = player.position - transform.position;
            dir.y = 0f;
            return dir.sqrMagnitude < 0.01f || Vector3.Dot(transform.forward, dir.normalized) >= minDot;
        }

        private Vector3 PlayerPushDirection()
        {
            Vector3 dir = player.position - transform.position;
            dir.y = 0f;
            return dir.sqrMagnitude > 0.01f ? dir.normalized : transform.forward;
        }

        private bool HasLineOfSight()
        {
            Vector3 eye = transform.position + Vector3.up * 2f;
            Vector3 target = player.position + Vector3.up * 1.2f;
            if (Physics.Linecast(eye, target, out RaycastHit hit, ~0, QueryTriggerInteraction.Ignore))
            {
                return hit.transform == player || hit.transform.IsChildOf(player) || hit.transform.IsChildOf(transform);
            }
            return true;
        }

        private void DamagePlayer(float amount)
        {
            if (playerHealth != null) playerHealth.TakeDamage(amount);
        }

        // Cao trào lúc chạm mặt lần đầu: rung mạnh cùng tiếng gầm
        private void ShakeOnFirstEncounter()
        {
            if (playerController != null) playerController.TriggerCameraShake(1.6f, 0.4f);
        }

        private void Roar()
        {
            if (!AudioManager.HasInstance) return;
            AudioLibrary lib = AudioManager.Instance.Library;
            if (lib != null && lib.bossRoar != null)
            {
                AudioManager.Instance.Play3D(lib.bossRoar, transform.position, 1f, 3f, 40f);
            }
            else
            {
                AudioManager.Instance.PlayMonsterAlert(transform.position, false);
            }
        }

        private void SpawnAcidProjectile()
        {
            if (AudioManager.HasInstance)
            {
                AudioLibrary lib = AudioManager.Instance.Library;
                if (lib != null && lib.bossAcidSpit != null) AudioManager.Instance.Play3D(lib.bossAcidSpit, transform.position, 1f, 2f, 30f);
            }

            Vector3 origin = transform.position + Vector3.up * 2.1f + transform.forward * 0.8f;
            Vector3 targetPos = IsPlayerConcealed()
                ? (hasLastKnownPlayerPos ? lastKnownPlayerPos : transform.position + transform.forward * 8f)
                : player.position;
            Vector3 target = targetPos + Vector3.up * 1.1f;
            BossAcidProjectile.Spawn(origin, (target - origin).normalized, acidSpeed, acidDamage, transform);
        }

        // ---------------- Lõi Ký Sinh ----------------

        private void BuildCore()
        {
            Transform existing = transform.Find("Boss_ParasiteCore");
            if (existing != null)
            {
                coreObject = existing.gameObject;
            }
            else
            {
                Transform anchor = FindDeep(transform, "mixamorig:Spine2") ?? FindDeep(transform, "mixamorig:Spine1") ?? transform;
                coreObject = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                coreObject.name = "Boss_ParasiteCore";
                coreObject.transform.SetParent(anchor, false);
                // Đặt lõi ra sau lưng, lồi ra ngoài lớp va chạm thân để đạn/dao từ phía sau trúng được lõi
                float bodyRadius = 0.4f;
                CapsuleCollider body = GetComponent<CapsuleCollider>();
                if (body != null) bodyRadius = body.radius * Mathf.Max(transform.lossyScale.x, transform.lossyScale.z);
                float worldSize = 0.45f * transform.lossyScale.y;
                Vector3 axisPoint = new Vector3(transform.position.x, anchor.position.y, transform.position.z);
                coreObject.transform.position = axisPoint - transform.forward * (bodyRadius + worldSize * 0.35f);
                Vector3 ls = anchor.lossyScale;
                coreObject.transform.localScale = new Vector3(worldSize / Mathf.Max(0.0001f, ls.x), worldSize / Mathf.Max(0.0001f, ls.y), worldSize / Mathf.Max(0.0001f, ls.z));
            }

            coreCollider = coreObject.GetComponent<Collider>();
            if (coreCollider is SphereCollider coreSphere)
            {
                coreSphere.radius = 0.68f;
            }
            BuildCoreVisual();
            if (coreRenderer != null)
            {
                Shader lit = Shader.Find("Universal Render Pipeline/Lit");
                Material m = lit != null ? new Material(lit) : new Material(coreRenderer.sharedMaterial);
                Color red = new Color(0.85f, 0.05f, 0.05f);
                if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", red);
                m.EnableKeyword("_EMISSION");
                if (m.HasProperty("_EmissionColor")) m.SetColor("_EmissionColor", red * 4f);
                coreRenderer.sharedMaterial = m;
                coreRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            RefreshCoreVisual();
        }

        // coreObject chỉ là vùng va chạm (phải lồi ra ngoài lớp va chạm thân để đạn / đồ ném trúng được).
        // Quả lõi đỏ nhìn thấy là object riêng, bám sát lưng theo xương sống ở mọi tư thế (khom, chạy, choáng...).
        private void BuildCoreVisual()
        {
            Renderer hitboxRenderer = coreObject.GetComponent<Renderer>();
            coreSpineLow = FindDeep(transform, "mixamorig:Spine1");
            coreSpine = FindDeep(transform, "mixamorig:Spine2");
            coreNeck = FindDeep(transform, "mixamorig:Neck");
            if (coreSpineLow == null || coreSpine == null || coreNeck == null)
            {
                coreRenderer = hitboxRenderer;
                return;
            }

            if (hitboxRenderer != null) hitboxRenderer.enabled = false;
            GameObject visual = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            visual.name = "Boss_ParasiteCore_Visual";
            Collider visualCollider = visual.GetComponent<Collider>();
            visualCollider.enabled = false;
            Destroy(visualCollider);
            coreVisual = visual.transform;
            coreVisual.SetParent(transform, false);
            coreVisual.localScale = Vector3.one * 0.45f;
            coreRenderer = visual.GetComponent<Renderer>();
            UpdateCoreVisual();
        }

        private void UpdateCoreVisual()
        {
            if (coreVisual == null) return;

            Vector3 spineAxis = (coreNeck.position - coreSpineLow.position).normalized;
            Vector3 back = -Vector3.ProjectOnPlane(transform.forward, spineAxis);
            if (back.sqrMagnitude < 0.0001f) return;
            coreVisual.position = coreSpine.position + back.normalized * (CoreBackOffset * transform.lossyScale.y);
        }

        private bool IsCoreHit(Collider hitCollider, Vector3? hitPoint, Vector3? attackerPos)
        {
            if (!IsCoreExposed) return false;
            if (hitCollider != null && hitCollider == coreCollider) return true;

            float scale = Mathf.Max(0.5f, transform.localScale.y);
            if (hitPoint.HasValue && coreObject != null)
            {
                if (Vector3.Distance(hitPoint.Value, coreObject.transform.position) <= 0.80f * scale)
                {
                    return true;
                }
            }

            // Đứng phía sau lưng Boss khi lõi đỏ đang lộ -> luôn tính trúng lõi, tránh bị CapsuleCollider thân nuốt đạn
            if (attackerPos.HasValue)
            {
                Vector3 toAttacker = attackerPos.Value - transform.position;
                toAttacker.y = 0f;
                if (toAttacker.sqrMagnitude > 0.01f && Vector3.Dot(transform.forward, toAttacker.normalized) < -0.15f)
                {
                    return true;
                }
            }

            return false;
        }

        private void RefreshCoreVisual()
        {
            bool show = IsCoreExposed && state != BossState.Dead;
            if (coreRenderer != null) coreRenderer.enabled = show;
            if (coreCollider != null) coreCollider.enabled = show;
        }

        private static Transform FindDeep(Transform root, string name)
        {
            if (root.name == name) return root;
            foreach (Transform c in root)
            {
                Transform r = FindDeep(c, name);
                if (r != null) return r;
            }
            return null;
        }
    }
}
