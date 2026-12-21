using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using EvoDNA.Audio;
using EvoDNA.Systems;
using EvoDNA.Interaction;
using EvoDNA.Player;

namespace EvoDNA.AI
{
    public enum MonsterVariant
    {
        Crawler_Floor1 = 0,     // Nhạy tiếng động, tầm nhìn ngắn, cho năng lực Dash
        Infiltrator_Floor2 = 1  // Tàng hình trong bóng tối, lộ diện khi chiếu đèn UV, cho năng lực Cloak
    }

    public enum MonsterState
    {
        Patrol = 0,
        Investigate = 1,
        Chase = 2,
        Attack = 3,
        Dead = 4
    }

    [RequireComponent(typeof(Animator))]
    public class MonsterAI : MonoBehaviour, IInteractable
    {
        [Header("Death Sound")]
        [SerializeField] private AudioClip deathSound;

        // Cached Animator Hashes & Shader Property IDs (Zero GC)
        private static readonly int SpeedHash = Animator.StringToHash("Speed");
        private static readonly int SwipeAttackHash = Animator.StringToHash("SwipeAttack");
        private static readonly int JumpAttackHash = Animator.StringToHash("JumpAttack");
        private static readonly int IsDeadHash = Animator.StringToHash("IsDead");
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int EmissionColorId = Shader.PropertyToID("_EmissionColor");
        private static readonly int SurfaceId = Shader.PropertyToID("_Surface");
        private static readonly int BlendId = Shader.PropertyToID("_Blend");
        private static readonly int SrcBlendId = Shader.PropertyToID("_SrcBlend");
        private static readonly int DstBlendId = Shader.PropertyToID("_DstBlend");
        private static readonly int ZWriteId = Shader.PropertyToID("_ZWrite");

        [Header("Monster Classification (GDD)")]
        [SerializeField] private MonsterVariant variant = MonsterVariant.Crawler_Floor1;
        [Tooltip("Hạ quái này có kích hoạt sự kiện ký sinh lần đầu (SB5 + CP3) không. Tắt cho quái đệ của Trùm ở Tầng Hầm")]
        [SerializeField] private bool triggersParasiteEvent = true;
        [SerializeField] private float maxHealth = 90f;
        [SerializeField] private float currentHealth = 90f;

        [Header("Ground Alignment (Chống lún chân xuống sàn)")]
        [SerializeField] private float footGroundOffset = 0.06f;

        [Header("Movement & Patrol (Base 1m Scale)")]
        [SerializeField] private float walkSpeed = 2.0f;
        [SerializeField] private float chaseSpeed = 5.2f;
        [SerializeField] private Transform[] patrolPoints;
        [SerializeField] private float waitAtPointTime = 2.0f;
        [Tooltip("Tắt mặc định: Quái không tự mở cửa, chỉ người chơi bấm [E] mới mở được.")]
        [SerializeField] private bool canOpenUnlockedDoors = false;

        [Header("Sensors (Base 1m Scale)")]
        [SerializeField] private float sightRange = 9f;
        [SerializeField] private float sightAngle = 110f;
        [SerializeField] private float hearingMultiplier = 1.35f;

        [Header("Combat (Base 1m Scale)")]
        [SerializeField] private float swipeRange = 2.1f;
        [SerializeField] private float jumpAttackMinRange = 3.2f;
        [SerializeField] private float jumpAttackMaxRange = 5.5f;
        [SerializeField] private float attackDamage = 25f;
        [SerializeField] private float attackCooldown = 1.8f;

        private Animator animator;
        private NavMeshAgent navAgent;
        private Collider selfCollider;
        private FirstPersonController playerController;
        private Transform playerTransform;
        private PlayerHealth playerHealth;
        private DNAAbilitySystem playerAbility;
        private Renderer[] meshRenderers;

        private Transform leftFootBone;
        private Transform rightFootBone;
        private Transform leftToeBone;
        private Transform rightToeBone;
        private readonly RaycastHit[] groundHits = new RaycastHit[8];
        private readonly RaycastHit[] sightHits = new RaycastHit[8];
        private readonly RaycastHit[] obstacleHits = new RaycastHit[8];
        private readonly Collider[] nearbyDoorCols = new Collider[8];
        private readonly List<Vector3> discoveredWaypoints = new List<Vector3>(64);
        private NavMeshPath cachedNavPath;

        private MonsterState currentState = MonsterState.Patrol;
        private Vector3 spawnOrigin;
        private Vector3 targetDestination;
        private Vector3 lastKnownPlayerPos;
        private Vector3 lastIssuedNavDestination;
        private float repathTimer;
        private float doorCheckTimer;
        private bool hasIssuedDestination;
        private Vector3 previousPatrolPoint;
        private Vector3 lastProgressCheckPos;
        private float progressCheckTimer;
        private float stuckTimer;
        private int currentPatrolIndex;
        private float stateTimer;
        private float lostSightTimer;
        private float lastAttackTime;
        private bool isPlayerHidden;
        private bool sawPlayerHide;
        private Vector3 witnessedHidingPos;
        [Header("Infiltrator Stealth & UV Cloak (GDD Sprint 3.1)")]
        [SerializeField] private float infiltratorCloakAlpha = 0.07f;
        [SerializeField] private float infiltratorFadeSpeed = 4.5f;
        [SerializeField] private float uvRevealLingerSeconds = 0.65f;
        [SerializeField] private Color uvRevealEmissionColor = new Color(0.45f, 0.14f, 0.85f, 1f);

        private bool isDnaAbsorbed;
        private bool isRevealedByUV;
        private float uvRevealLingerTimer;
        private float lastUvRevealAlertTime = -99f;
        private float currentInfiltratorAlpha = 1f;
        private float lastAppliedInfiltratorAlpha = -1f;
        private bool lastAppliedInfiltratorUvGlow;
        private bool hasAppliedInfiltratorVisuals;
        private readonly List<Material> infiltratorClonedMaterials = new List<Material>(8);
        private readonly List<Color> infiltratorBaseColors = new List<Color>(8);
        private bool infiltratorMaterialsReady;
        private float deadFloorY;
        private bool hasDeadFloorY;
        private Light dnaRedGlowLight;
        private AudioSource idleLoopSource;
        private MonsterAbilityType abilityRewardOverride = MonsterAbilityType.None;
        private float initialCapsuleHeight = 1.8f;
        private float initialCapsuleRadius = 0.35f;
        private Vector3 initialCapsuleCenter = new Vector3(0f, 0.9f, 0f);

        [Header("Stun & GDD Timers")]
        [SerializeField] private float stunTimer = 0f;
        [SerializeField] private float sightLossChaseSeconds = 8.0f;
        [SerializeField] private float investigateSearchSeconds = 12.0f;

        private static readonly HashSet<MonsterAI> ActiveMonsters = new HashSet<MonsterAI>();

        public static int GetHighestAlertLevel()
        {
            int highest = 0;
            foreach (MonsterAI m in ActiveMonsters)
            {
                if (m == null || !m.isActiveAndEnabled || m.IsDead) continue;
                if (m.currentState == MonsterState.Chase || m.currentState == MonsterState.Attack) return 2;
                if (m.currentState == MonsterState.Investigate) highest = 1;
            }
            return highest;
        }

        public static bool IsAnyMonsterAttackingNear(Vector3 pos, float radius)
        {
            float rSqr = radius * radius;
            foreach (MonsterAI m in ActiveMonsters)
            {
                if (m == null || !m.isActiveAndEnabled || m.IsDead) continue;
                if ((m.currentState == MonsterState.Attack || m.currentState == MonsterState.Chase) &&
                    (m.transform.position - pos).sqrMagnitude <= rSqr)
                {
                    return true;
                }
            }
            return false;
        }

        public bool IsStunned => stunTimer > 0f;
        public bool IsDead => currentState == MonsterState.Dead;
        public float CurrentHealth => currentHealth;
        public bool IsDnaAbsorbed => isDnaAbsorbed;
        public bool IsUnawareOfPlayer => currentState == MonsterState.Patrol || currentState == MonsterState.Investigate;
        public bool CanBeAbsorbed => currentState == MonsterState.Dead && !isDnaAbsorbed;
        public MonsterAbilityType AbilityReward
        {
            get
            {
                if (abilityRewardOverride != MonsterAbilityType.None) return abilityRewardOverride;
                if (!triggersParasiteEvent && variant == MonsterVariant.Crawler_Floor1)
                    return MonsterAbilityType.ArmorPiercingAmmo;
                return variant == MonsterVariant.Crawler_Floor1
                    ? MonsterAbilityType.CrawlerDash
                    : MonsterAbilityType.InfiltratorCloak;
            }
        }

        public void SetAbilityRewardOverride(MonsterAbilityType overrideAbility)
        {
            abilityRewardOverride = overrideAbility;
        }
        public MonsterVariant Variant => variant;

        private void Awake()
        {
            animator = GetComponent<Animator>();
            navAgent = GetComponent<NavMeshAgent>();
            selfCollider = GetComponent<Collider>();
            if (selfCollider is CapsuleCollider cap)
            {
                initialCapsuleHeight = cap.height;
                initialCapsuleRadius = cap.radius;
                initialCapsuleCenter = cap.center;
            }
            meshRenderers = GetComponentsInChildren<Renderer>();
            spawnOrigin = transform.position;
            lastProgressCheckPos = transform.position;
            currentHealth = maxHealth;
            cachedNavPath = new NavMeshPath();

            if (animator != null)
            {
                animator.applyRootMotion = false;
                if (animator.isHuman)
                {
                    leftFootBone = animator.GetBoneTransform(HumanBodyBones.LeftFoot);
                    rightFootBone = animator.GetBoneTransform(HumanBodyBones.RightFoot);
                    leftToeBone = animator.GetBoneTransform(HumanBodyBones.LeftToes);
                    rightToeBone = animator.GetBoneTransform(HumanBodyBones.RightToes);
                }
            }
        }

        private static NavMeshDataInstance runtimeNavMeshInstance;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticNavState()
        {
            runtimeNavMeshInstance = default;
            ActiveMonsters.Clear();
        }

        private static GameObject FindActiveMapRoot()
        {
            GameObject map = GameObject.Find("Demo_moitruong_0212");
            if (map != null) return map;

            Unity.AI.Navigation.NavMeshSurface surface = FindFirstObjectByType<Unity.AI.Navigation.NavMeshSurface>();
            if (surface != null) return surface.gameObject;

            GameObject[] roots = UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetRootGameObjects();
            for (int i = 0; i < roots.Length; i++)
            {
                if (roots[i] != null && roots[i].name.StartsWith("Demo_moitruong", System.StringComparison.OrdinalIgnoreCase))
                {
                    return roots[i];
                }
            }
            return null;
        }

        private void Start()
        {
            playerController = FindFirstObjectByType<FirstPersonController>();
            if (playerController != null)
            {
                playerTransform = playerController.transform;
                playerHealth = playerController.GetComponent<PlayerHealth>();
                playerAbility = playerController.GetComponent<DNAAbilitySystem>();
            }

            // Quái tắt sẵn trong Scene (ví dụ Bóng Ma) được tải lại từ khe lưu ở dạng xác TRƯỚC khi Start chạy:
            // giữ nguyên xác (không bật lại NavMeshAgent, không dịch chuyển, không tàng hình lại).
            if (currentState == MonsterState.Dead)
            {
                if (variant == MonsterVariant.Infiltrator_Floor2)
                {
                    InitializeInfiltratorMaterials();
                    currentInfiltratorAlpha = 1f;
                    ApplyInfiltratorVisuals(1f, false);
                }
                return;
            }

            float scale = Mathf.Max(0.5f, transform.localScale.y);
            InitializeNavMeshAndAgent(scale);
            DiscoverWalkableWaypointsAcrossMap(scale);

            // Chỉ tự dựng NavMesh runtime dự phòng khi Scene CHƯA được Bake NavMeshSurface sẵn
            if (navAgent != null && !navAgent.isOnNavMesh)
            {
                BuildRuntimeNavMeshForMap(scale);
                if (NavMesh.SamplePosition(transform.position, out NavMeshHit reHit, 8f * scale, NavMesh.AllAreas))
                {
                    navAgent.Warp(reHit.position);
                }
                DiscoverWalkableWaypointsAcrossMap(scale);
            }

            // Đẩy nhẹ quái Tầng 2 (Infiltrator) lùi sâu vào hành lang nếu bị đặt sát ngay trước cửa thang máy
            RelocateAwayFromElevatorDoorIfNeeded(scale);

            PickNextPatrolPoint();
            SetupMonster3DIdleAudio();
            if (variant == MonsterVariant.Infiltrator_Floor2)
            {
                InitializeInfiltratorMaterials();
                currentInfiltratorAlpha = infiltratorCloakAlpha;
                ApplyInfiltratorVisuals(currentInfiltratorAlpha, false);
            }
        }

        private void RelocateAwayFromElevatorDoorIfNeeded(float scale)
        {
            if (variant != MonsterVariant.Infiltrator_Floor2) return;
            // Chỉ dịch chuyển khi quái bị đặt quá sát ngay cửa thang máy (< 4.5m)
            if (!ElevatorController.IsNearAnyElevatorDoor(transform.position, 4.5f)) return;

            Vector3 chosenPos = Vector3.zero;
            float bestScore = -1f;
            bool found = false;
            Vector3 fromEye = transform.position + Vector3.up * (1.2f * scale);

            // Chỉ chọn waypoint nằm TRONG CÙNG HÀNH LANG (có đường nhìn thẳng không bị tường/cửa chắn)
            // để tuyệt đối không bao giờ dịch chuyển quái vào bên trong phòng kín.
            for (int i = 0; i < discoveredWaypoints.Count; i++)
            {
                Vector3 wp = discoveredWaypoints[i];
                if (Mathf.Abs(wp.y - transform.position.y) > 1.2f * scale) continue;
                if (ElevatorController.IsNearAnyElevatorDoor(wp, 5.5f)) continue;

                float dSqr = (wp - transform.position).sqrMagnitude;
                if (dSqr < 30f || dSqr > 225f) continue;

                Vector3 toEye = wp + Vector3.up * (1.2f * scale);
                if (IsSegmentBlockedByWorld(fromEye, toEye) || IsSegmentBlockedByWorld(toEye, fromEye))
                {
                    continue;
                }

                if (!IsPointReachableWithCompletePath(wp)) continue;

                float edgeClearance = 0.5f;
                if (NavMesh.FindClosestEdge(wp, out NavMeshHit edgeHit, NavMesh.AllAreas))
                {
                    edgeClearance = edgeHit.distance;
                }

                float score = edgeClearance * 3.0f + Mathf.Min(12f, Mathf.Sqrt(dSqr)) * 0.25f;
                if (score > bestScore)
                {
                    bestScore = score;
                    chosenPos = wp;
                    found = true;
                }
            }

            if (found)
            {
                if (navAgent != null && navAgent.isActiveAndEnabled && navAgent.isOnNavMesh)
                {
                    navAgent.Warp(chosenPos);
                }
                else
                {
                    transform.position = chosenPos;
                }
                spawnOrigin = chosenPos;
                lastProgressCheckPos = chosenPos;
            }
        }

        private void OnDestroy()
        {
            for (int i = 0; i < infiltratorClonedMaterials.Count; i++)
            {
                if (infiltratorClonedMaterials[i] != null)
                {
                    Destroy(infiltratorClonedMaterials[i]);
                }
            }
            infiltratorClonedMaterials.Clear();
            infiltratorBaseColors.Clear();
        }

        private void InitializeInfiltratorMaterials()
        {
            if (infiltratorMaterialsReady || meshRenderers == null) return;
            infiltratorMaterialsReady = true;

            for (int i = 0; i < meshRenderers.Length; i++)
            {
                Renderer r = meshRenderers[i];
                if (r == null) continue;

                Material[] shared = r.sharedMaterials;
                if (shared == null || shared.Length == 0) continue;

                Material[] instanced = new Material[shared.Length];
                for (int m = 0; m < shared.Length; m++)
                {
                    if (shared[m] == null) continue;
                    Material mat = new Material(shared[m]);
                    ConfigureMaterialForGhostTransparency(mat);
                    instanced[m] = mat;

                    Color baseCol = mat.HasProperty(BaseColorId)
                        ? mat.GetColor(BaseColorId)
                        : (mat.HasProperty(ColorId) ? mat.GetColor(ColorId) : Color.white);
                    infiltratorClonedMaterials.Add(mat);
                    infiltratorBaseColors.Add(baseCol);
                }

                r.materials = instanced;
            }
        }

        private static void ConfigureMaterialForGhostTransparency(Material mat)
        {
            if (mat == null) return;

            if (mat.HasProperty(SurfaceId)) mat.SetFloat(SurfaceId, 1f); // URP Transparent
            if (mat.HasProperty(BlendId)) mat.SetFloat(BlendId, 0f);     // Alpha blend
            if (mat.HasProperty(SrcBlendId)) mat.SetFloat(SrcBlendId, (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            if (mat.HasProperty(DstBlendId)) mat.SetFloat(DstBlendId, (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            if (mat.HasProperty(ZWriteId)) mat.SetFloat(ZWriteId, 0f);

            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            if (mat.HasProperty(EmissionColorId))
            {
                mat.EnableKeyword("_EMISSION");
                mat.SetColor(EmissionColorId, Color.black);
            }
            mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        }

        private void SetupMonster3DIdleAudio()
        {
            AudioLibrary lib = AudioManager.Instance.Library;
            if (lib == null) return;

            AudioClip idleClip = variant == MonsterVariant.Infiltrator_Floor2 ? lib.infiltratorWhisper : lib.crawlerIdleLoop;
            if (idleClip == null) return;

            idleLoopSource = gameObject.AddComponent<AudioSource>();
            idleLoopSource.clip = idleClip;
            idleLoopSource.loop = true;
            idleLoopSource.playOnAwake = false;
            idleLoopSource.spatialBlend = 1f;
            idleLoopSource.rolloffMode = AudioRolloffMode.Logarithmic;
            idleLoopSource.minDistance = 2.0f;
            idleLoopSource.maxDistance = 17.0f;
            idleLoopSource.volume = 0.42f;
            idleLoopSource.dopplerLevel = 0f;
            idleLoopSource.Play();
        }

        private void DiscoverWalkableWaypointsAcrossMap(float scale)
        {
            discoveredWaypoints.Clear();
            GameObject mapRoot = FindActiveMapRoot();
            Bounds scanBounds = new Bounds(spawnOrigin, new Vector3(45f * scale, 6f * scale, 45f * scale));

            if (mapRoot != null)
            {
                Renderer[] rends = mapRoot.GetComponentsInChildren<Renderer>(false);
                if (rends.Length > 0)
                {
                    scanBounds = rends[0].bounds;
                    for (int i = 1; i < rends.Length; i++)
                    {
                        scanBounds.Encapsulate(rends[i].bounds);
                    }
                }
            }

            float step = 3.6f * scale;
            float baseY = transform.position.y;
            float minClearanceFromWall = 0.45f * scale;

            for (float x = scanBounds.min.x + step * 0.5f; x <= scanBounds.max.x - step * 0.5f; x += step)
            {
                for (float z = scanBounds.min.z + step * 0.5f; z <= scanBounds.max.z - step * 0.5f; z += step)
                {
                    Vector3 sampleTest = new Vector3(x, baseY, z);
                    if (NavMesh.SamplePosition(sampleTest, out NavMeshHit hit, 3.5f * scale, NavMesh.AllAreas))
                    {
                        // Chỉ nhận các điểm nằm cùng tầng độ cao với quái vật
                        if (Mathf.Abs(hit.position.y - baseY) > 1.8f * scale)
                        {
                            continue;
                        }

                        Vector3 safePt = hit.position;
                        // Đẩy điểm tuần tra ra giữa hành lang/phòng để quái không bao giờ đi sát mép tường
                        if (NavMesh.FindClosestEdge(safePt, out NavMeshHit edgeHit, NavMesh.AllAreas))
                        {
                            if (edgeHit.distance < minClearanceFromWall)
                            {
                                Vector3 pushed = safePt + edgeHit.normal * (minClearanceFromWall - edgeHit.distance + 0.25f * scale);
                                if (NavMesh.SamplePosition(pushed, out NavMeshHit pushedHit, 1.5f * scale, NavMesh.AllAreas))
                                {
                                    safePt = pushedHit.position;
                                }
                                else
                                {
                                    continue;
                                }
                            }
                        }

                        discoveredWaypoints.Add(safePt);
                    }
                }
            }
        }

        private void InitializeNavMeshAndAgent(float scale)
        {
            // Nếu Scene chưa có dữ liệu NavMesh được Bake sẵn, tự động dựng nhanh NavMesh dự phòng
            if (!NavMesh.SamplePosition(transform.position, out _, 8f * scale, NavMesh.AllAreas))
            {
                BuildRuntimeNavMeshForMap(scale);
            }

            if (navAgent == null)
            {
                navAgent = GetComponent<NavMeshAgent>();
            }
            if (navAgent == null)
            {
                navAgent = gameObject.AddComponent<NavMeshAgent>();
            }

            navAgent.agentTypeID = 0;
            navAgent.radius = 0.26f;
            navAgent.height = 1.8f;
            navAgent.baseOffset = 0f;
            navAgent.angularSpeed = 360f;
            navAgent.acceleration = 28f * scale;
            navAgent.stoppingDistance = 0.85f * scale;
            navAgent.autoBraking = true;
            navAgent.obstacleAvoidanceType = ObstacleAvoidanceType.HighQualityObstacleAvoidance;

            // Để NavMeshAgent trực tiếp dẫn hướng & di chuyển theo đúng lưới NavMesh đã Bake (mượt qua cửa, hành lang, cầu thang)
            navAgent.updatePosition = true;
            navAgent.updateRotation = false;
            navAgent.enabled = true;

            if (NavMesh.SamplePosition(transform.position, out NavMeshHit hit, 8f * scale, NavMesh.AllAreas))
            {
                navAgent.Warp(hit.position);
            }
        }

        private void SetAgentDestination(Vector3 dest, bool forceRepath = false)
        {
            targetDestination = dest;
            if (navAgent == null || !navAgent.isActiveAndEnabled || !navAgent.isOnNavMesh)
            {
                return;
            }

            if (!forceRepath && hasIssuedDestination && (dest - lastIssuedNavDestination).sqrMagnitude < 0.09f)
            {
                return;
            }

            Vector3 navDest = dest;
            if (NavMesh.SamplePosition(dest, out NavMeshHit hit, 2.5f, NavMesh.AllAreas))
            {
                navDest = hit.position;
            }

            navAgent.isStopped = false;
            navAgent.SetDestination(navDest);
            lastIssuedNavDestination = dest;
            hasIssuedDestination = true;
            repathTimer = 0f;
        }

        public static void BuildRuntimeNavMeshForMap(float scale)
        {
            GameObject mapRoot = FindActiveMapRoot();
            Transform collectRoot = mapRoot != null ? mapRoot.transform : null;

            // Tạm ẩn Collider của Cửa và Đồ vật kéo đẩy trong 1 tích tắc khi lấy mẫu mặt sàn tĩnh
            // để đường đi qua các khung cửa luôn thông suốt (Cửa đóng và Đồ vật sẽ tự cắt lưới bằng NavMeshObstacle).
            DoorController[] doors = FindObjectsByType<DoorController>(FindObjectsSortMode.None);
            DraggableProp[] props = FindObjectsByType<DraggableProp>(FindObjectsSortMode.None);
            List<Collider> tempDisabledColliders = new List<Collider>(128);

            for (int i = 0; i < doors.Length; i++)
            {
                Collider[] cols = doors[i].GetComponentsInChildren<Collider>();
                for (int c = 0; c < cols.Length; c++)
                {
                    if (cols[c] != null && cols[c].enabled)
                    {
                        cols[c].enabled = false;
                        tempDisabledColliders.Add(cols[c]);
                    }
                }
            }

            for (int i = 0; i < props.Length; i++)
            {
                Collider[] cols = props[i].GetComponentsInChildren<Collider>();
                for (int c = 0; c < cols.Length; c++)
                {
                    if (cols[c] != null && cols[c].enabled)
                    {
                        cols[c].enabled = false;
                        tempDisabledColliders.Add(cols[c]);
                    }
                }
            }

            List<NavMeshBuildSource> sources = new List<NavMeshBuildSource>();
            List<NavMeshBuildMarkup> markups = new List<NavMeshBuildMarkup>();

            NavMeshBuilder.CollectSources(
                collectRoot,
                ~0,
                NavMeshCollectGeometry.PhysicsColliders,
                0,
                markups,
                sources
            );

            for (int i = 0; i < tempDisabledColliders.Count; i++)
            {
                if (tempDisabledColliders[i] != null)
                {
                    tempDisabledColliders[i].enabled = true;
                }
            }

            NavMeshBuildSettings settings = NavMesh.GetSettingsByID(0);
            settings.agentRadius = 0.14f * scale;
            settings.agentHeight = 1.6f * scale;
            settings.agentClimb = 0.38f * scale;
            settings.agentSlope = 45f;
            settings.overrideVoxelSize = true;
            settings.voxelSize = 0.075f * scale; // Tương đương ~1.5 đơn vị thế giới -> Thông suốt mọi khung cửa hẹp và Bake trong 0.15s
            settings.minRegionArea = 8f;

            Bounds worldBounds = new Bounds(Vector3.zero, new Vector3(3000f, 1000f, 3000f));
            if (mapRoot != null)
            {
                Renderer[] rends = mapRoot.GetComponentsInChildren<Renderer>();
                if (rends.Length > 0)
                {
                    worldBounds = rends[0].bounds;
                    for (int i = 1; i < rends.Length; i++)
                    {
                        worldBounds.Encapsulate(rends[i].bounds);
                    }
                    worldBounds.Expand(50f);
                }
            }

            NavMeshData navData = NavMeshBuilder.BuildNavMeshData(
                settings,
                sources,
                worldBounds,
                Vector3.zero,
                Quaternion.identity
            );

            if (navData != null)
            {
                if (runtimeNavMeshInstance.valid)
                {
                    NavMesh.RemoveNavMeshData(runtimeNavMeshInstance);
                }
                runtimeNavMeshInstance = NavMesh.AddNavMeshData(navData);
            }
        }

        private void OnEnable()
        {
            ActiveMonsters.Add(this);
            GameEvents.OnNoiseEmitted += HandleNoiseHeard;
            GameEvents.OnPlayerHiddenChanged += HandlePlayerHiddenChanged;
            GameEvents.OnUVLightUpdated += HandleUVLightUpdated;
        }

        private void OnDisable()
        {
            ActiveMonsters.Remove(this);
            GameEvents.OnNoiseEmitted -= HandleNoiseHeard;
            GameEvents.OnPlayerHiddenChanged -= HandlePlayerHiddenChanged;
            GameEvents.OnUVLightUpdated -= HandleUVLightUpdated;
        }

        private void Update()
        {
            if (GameFlowManager.IsGameplayBlocked)
            {
                if (idleLoopSource != null && idleLoopSource.isPlaying) idleLoopSource.Pause();
                return;
            }
            else if (idleLoopSource != null && currentState != MonsterState.Dead && !idleLoopSource.isPlaying)
            {
                if (idleLoopSource.time > 0f) idleLoopSource.UnPause();
                else idleLoopSource.Play();
            }

            if (currentState == MonsterState.Dead)
            {
                if (dnaRedGlowLight != null && !isDnaAbsorbed)
                {
                    dnaRedGlowLight.intensity = 1.6f + Mathf.Sin(Time.time * 4.2f) * 0.75f;
                }
                return;
            }

            UpdateInfiltratorVisibility();

            // Xử lý trạng thái bị choáng
            if (IsStunned)
            {
                stunTimer = Mathf.Max(0f, stunTimer - Time.deltaTime);
                StopMovement();
                if (animator != null)
                {
                    animator.speed = 0f;
                }

                if (!IsStunned)
                {
                    if (animator != null)
                    {
                        animator.speed = 1f;
                    }
                    hasIssuedDestination = false;
                }

                return;
            }

            float scale = Mathf.Max(0.1f, transform.localScale.y);

            // Cửa thang máy đóng lại (hoặc cửa/tường chắn giữa) khi quái đang vung móng: huỷ đòn ngay
            // để móng không cào xuyên qua cửa.
            CancelAttackIfBlocked(scale);

            if (canOpenUnlockedDoors)
            {
                TryOpenNearbyUnlockedDoor(scale);
            }

            if (CanSeePlayer(scale))
            {
                lastKnownPlayerPos = playerTransform.position;
                if (currentState != MonsterState.Chase && currentState != MonsterState.Attack)
                {
                    currentState = MonsterState.Chase;
                    AudioManager.Instance.PlayMonsterAlert(transform.position, variant == MonsterVariant.Infiltrator_Floor2);
                    SetAgentDestination(playerTransform.position, forceRepath: true);
                }
            }

            switch (currentState)
            {
                case MonsterState.Patrol:
                    UpdatePatrol(scale);
                    break;
                case MonsterState.Investigate:
                    UpdateInvestigate(scale);
                    break;
                case MonsterState.Chase:
                    UpdateChase(scale);
                    break;
                case MonsterState.Attack:
                    UpdateAttack(scale);
                    break;
            }
        }

        private void LateUpdate()
        {
            float scale = Mathf.Max(0.1f, transform.localScale.y);

            // Khi đã chết: luôn ép đáy thực tế của xác quái nằm áp sát mặt sàn (chống bay lơ lửng khi phát clip Mutant Dying)
            if (currentState == MonsterState.Dead)
            {
                AlignDeadCorpseToFloor(scale);
                return;
            }

            // Khi NavMeshAgent đang chủ động lái vị trí trên mặt lưới Bake chuẩn, không kéo giật transform.position theo chân nữa
            if (navAgent != null && navAgent.isActiveAndEnabled && navAgent.isOnNavMesh && navAgent.updatePosition)
            {
                return;
            }

            AlignFeetToFloor(scale);
        }

        private bool TrySampleFloorY(Vector3 worldPos, float scale, out float floorY)
        {
            Vector3 rayOrigin = worldPos + Vector3.up * (1.2f * scale);
            int hitCount = Physics.RaycastNonAlloc(rayOrigin, Vector3.down, groundHits, 4.5f * scale, ~0, QueryTriggerInteraction.Ignore);

            floorY = float.MinValue;
            for (int i = 0; i < hitCount; i++)
            {
                Collider c = groundHits[i].collider;
                if (c == null || c == selfCollider || c.transform.IsChildOf(transform))
                {
                    continue;
                }
                if (playerTransform != null && (c.transform == playerTransform || c.transform.IsChildOf(playerTransform)))
                {
                    continue;
                }
                if (groundHits[i].normal.y < 0.65f)
                {
                    continue;
                }
                if (groundHits[i].point.y > floorY)
                {
                    floorY = groundHits[i].point.y;
                }
            }

            return floorY > float.MinValue;
        }

        private float corpseBoundsCorrection;
        private float corpseCalibrateTimer;
        private float corpseCalibrateUntil = -1f;

        private void BeginCorpseFloorCalibration(float seconds)
        {
            corpseBoundsCorrection = 0f;
            corpseCalibrateTimer = 0f;
            corpseCalibrateUntil = Time.time + seconds;
        }

        private void AlignDeadCorpseToFloor(float scale)
        {
            if (!hasDeadFloorY)
            {
                hasDeadFloorY = TrySampleFloorY(transform.position, scale, out deadFloorY);
                if (!hasDeadFloorY) return;
            }

            float lowestMeshY = float.MaxValue;
            if (CorpseFloorUtility.TryGetBoundsMinY(meshRenderers, null, out float boundsMinY))
            {
                // Trong lúc hoạt ảnh ngã đang chạy: định kỳ đo điểm thấp nhất thật của thân để bù sai lệch của khung bao,
                // tránh xác quái bị lơ lửng phía trên sàn
                if (Time.time <= corpseCalibrateUntil)
                {
                    corpseCalibrateTimer -= Time.deltaTime;
                    if (corpseCalibrateTimer <= 0f)
                    {
                        corpseCalibrateTimer = 0.25f;
                        if (CorpseFloorUtility.TryGetBodyBottomY(meshRenderers, null, out float realLowestY))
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
                float deltaY = targetBottomY - lowestMeshY;
                pos.y += deltaY;
            }
            else
            {
                pos.y = deadFloorY;
            }
            transform.position = pos;
        }

        private void AlignFeetToFloor(float scale)
        {
            if (!TrySampleFloorY(transform.position, scale, out float groundY))
            {
                return;
            }

            float targetFloorY = groundY + (footGroundOffset * scale);

            // Kiểm tra vị trí xương bàn chân / mũi chân thấp nhất sau khi Animator đã chạy
            float lowestBoneY = float.MaxValue;
            if (leftFootBone != null && leftFootBone.position.y < lowestBoneY) lowestBoneY = leftFootBone.position.y;
            if (rightFootBone != null && rightFootBone.position.y < lowestBoneY) lowestBoneY = rightFootBone.position.y;
            if (leftToeBone != null && leftToeBone.position.y < lowestBoneY) lowestBoneY = leftToeBone.position.y;
            if (rightToeBone != null && rightToeBone.position.y < lowestBoneY) lowestBoneY = rightToeBone.position.y;

            if (lowestBoneY < float.MaxValue)
            {
                float correctionY = targetFloorY - lowestBoneY;
                Vector3 pos = transform.position;
                pos.y += correctionY;
                transform.position = pos;
            }
            else
            {
                Vector3 pos = transform.position;
                pos.y = targetFloorY;
                transform.position = pos;
            }
        }

        private void UpdatePatrol(float scale)
        {
            if (HasReachedOrBlockedOnPath(scale, 1.25f * scale))
            {
                StopMovement();
                stateTimer += Time.deltaTime;
                // Xoay người quan sát 2 bên hành lang/phòng tự nhiên khi đứng nghỉ tuần tra
                transform.Rotate(0f, Mathf.Sin(stateTimer * 3.0f) * 48f * Time.deltaTime, 0f);

                if (stateTimer >= waitAtPointTime)
                {
                    stateTimer = 0f;
                    PickNextPatrolPoint();
                }
                return;
            }

            MoveTowards(targetDestination, walkSpeed * scale, scale, 0.5f);
        }

        private void TryOpenNearbyUnlockedDoor(float scale)
        {
            doorCheckTimer -= Time.deltaTime;
            if (doorCheckTimer > 0f) return;
            doorCheckTimer = 0.4f;

            Vector3 checkPos = transform.position + transform.forward * (0.85f * scale) + Vector3.up * (1.0f * scale);
            int hitCount = Physics.OverlapSphereNonAlloc(checkPos, 1.15f * scale, nearbyDoorCols, ~0, QueryTriggerInteraction.Collide);
            for (int i = 0; i < hitCount; i++)
            {
                if (nearbyDoorCols[i] == null) continue;
                DoorController door = nearbyDoorCols[i].GetComponentInParent<DoorController>();
                if (door != null && !door.IsOpen && !door.IsLockedForMonster)
                {
                    door.TryOpenByMonster();
                }
            }
        }

        private void UpdateInvestigate(float scale)
        {
            if (HasReachedOrBlockedOnPath(scale, 1.45f * scale))
            {
                StopMovement();
                stateTimer += Time.deltaTime;
                // Quay đầu dò xét xung quanh kỹ hơn khi tới điểm có tiếng động hoặc dấu vết người chơi
                transform.Rotate(0f, Mathf.Sin(stateTimer * 3.8f) * 65f * Time.deltaTime, 0f);

                if (stateTimer >= investigateSearchSeconds)
                {
                    stateTimer = 0f;
                    currentState = MonsterState.Patrol;
                    PickNextPatrolPoint();
                }
                return;
            }

            MoveTowards(targetDestination, walkSpeed * 1.35f * scale, scale, 0.65f);
        }

        private bool HasReachedOrBlockedOnPath(float scale, float fallbackThreshold)
        {
            Vector3 flatDiff = targetDestination - transform.position;
            flatDiff.y = 0f;
            if (flatDiff.sqrMagnitude <= fallbackThreshold * fallbackThreshold)
            {
                return true;
            }

            if (navAgent != null && navAgent.isActiveAndEnabled && navAgent.isOnNavMesh)
            {
                if (!hasIssuedDestination)
                {
                    return false;
                }

                if (navAgent.pathPending)
                {
                    return false;
                }

                if (navAgent.hasPath && navAgent.remainingDistance <= navAgent.stoppingDistance + (0.35f * scale))
                {
                    return true;
                }

                if (navAgent.hasPath &&
                    (navAgent.pathStatus == NavMeshPathStatus.PathInvalid || navAgent.pathStatus == NavMeshPathStatus.PathPartial) &&
                    navAgent.remainingDistance <= 1.2f * scale)
                {
                    return true;
                }
            }

            return false;
        }

        private void UpdateChase(float scale)
        {
            // GDD Bảng 8.10: Nếu quái nhìn thấy người chơi chui vào điểm ẩn nấp -> lao tới lôi ra ngoài!
            if (sawPlayerHide && HidingSpot.ActivePlayerHidingSpot != null)
            {
                Vector3 hideDiff = witnessedHidingPos - transform.position;
                hideDiff.y = 0f;
                if (hideDiff.sqrMagnitude <= (2.3f * scale) * (2.3f * scale))
                {
                    sawPlayerHide = false;
                    HidingSpot.ActivePlayerHidingSpot.ForcePullPlayerOut(30f);
                    return;
                }

                MoveTowards(witnessedHidingPos, chaseSpeed * scale, scale, 1.0f);
                return;
            }

            if (playerTransform == null || IsPlayerConcealed() || IsPlayerProtectedInElevator())
            {
                sawPlayerHide = false;
                lostSightTimer = 0f;
                stateTimer = 0f;
                if (IsPlayerProtectedInElevator())
                {
                    currentState = MonsterState.Patrol;
                    PickNextPatrolPoint();
                }
                else
                {
                    currentState = MonsterState.Investigate;
                }
                return;
            }

            bool hasLOS = HasClearLineOfSightToPlayer(scale);
            if (hasLOS)
            {
                lostSightTimer = 0f;
                lastKnownPlayerPos = playerTransform.position;
                targetDestination = lastKnownPlayerPos;
            }
            else
            {
                lostSightTimer += Time.deltaTime;
                // Cho phép bám góc cua rất ngắn (0.5s), sau đó chỉ chạy tới vị trí nhìn thấy cuối cùng (không nhìn xuyên tường 8s)
                if (lostSightTimer <= 0.5f)
                {
                    lastKnownPlayerPos = playerTransform.position;
                }

                if (lostSightTimer <= sightLossChaseSeconds)
                {
                    targetDestination = lastKnownPlayerPos;
                    Vector3 toLast = lastKnownPlayerPos - transform.position;
                    toLast.y = 0f;
                    if (lostSightTimer > 1.0f && toLast.sqrMagnitude <= (1.35f * scale) * (1.35f * scale))
                    {
                        lostSightTimer = 0f;
                        currentState = MonsterState.Investigate;
                        stateTimer = 0f;
                        return;
                    }
                }
                else
                {
                    lostSightTimer = 0f;
                    currentState = MonsterState.Investigate;
                    stateTimer = 0f;
                    return;
                }
            }

            Vector3 diff = playerTransform.position - transform.position;
            diff.y = 0f;
            float distSqr = diff.sqrMagnitude;

            float scaledSwipe = swipeRange * scale;
            float scaledJumpMin = jumpAttackMinRange * scale;
            float scaledJumpMax = jumpAttackMaxRange * scale;

            if (hasLOS && distSqr <= scaledSwipe * scaledSwipe)
            {
                currentState = MonsterState.Attack;
                return;
            }

            if (hasLOS &&
                distSqr >= scaledJumpMin * scaledJumpMin &&
                distSqr <= scaledJumpMax * scaledJumpMax &&
                Time.time - lastAttackTime >= attackCooldown * 1.5f)
            {
                PerformAttack(isJumpAttack: true);
                return;
            }

            MoveTowards(targetDestination, chaseSpeed * scale, scale, 1.0f);
        }

        private void UpdateAttack(float scale)
        {
            if (playerTransform == null || IsPlayerConcealed() || IsPlayerProtectedInElevator() || !HasClearLineOfSightToPlayer(scale))
            {
                if (IsPlayerProtectedInElevator())
                {
                    currentState = MonsterState.Patrol;
                    PickNextPatrolPoint();
                }
                else
                {
                    currentState = MonsterState.Investigate;
                }
                stateTimer = 0f;
                return;
            }

            StopMovement();

            Vector3 lookDir = playerTransform.position - transform.position;
            lookDir.y = 0f;
            if (lookDir.sqrMagnitude > 0.001f)
            {
                transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(lookDir), Time.deltaTime * 8f);
            }

            float scaledSwipe = swipeRange * 1.15f * scale;
            if (lookDir.sqrMagnitude > scaledSwipe * scaledSwipe)
            {
                currentState = MonsterState.Chase;
                return;
            }

            if (Time.time - lastAttackTime >= attackCooldown)
            {
                PerformAttack(isJumpAttack: false);
            }
        }

        private void PerformAttack(bool isJumpAttack)
        {
            lastAttackTime = Time.time;
            if (animator != null) animator.speed = 1f;
            animator.SetTrigger(isJumpAttack ? JumpAttackHash : SwipeAttackHash);
            AudioManager.Instance.PlayMonsterAttack(transform.position);

            if (playerHealth != null && !IsPlayerConcealed() && !IsPlayerProtectedInElevator())
            {
                playerHealth.TakeDamage(attackDamage);
                if (variant == MonsterVariant.Infiltrator_Floor2 && EvoDNA.UI.GameHUDManager.HasInstance)
                {
                    // GDD Sprint 3.1: Đòn cào của Infiltrator để lại vệt cào rõ trên màn hình trong 1 giây
                    EvoDNA.UI.GameHUDManager.Instance.ShowInfiltratorClawMarks(1.0f);
                }
            }
        }

        // Tên state đòn đánh và state đi bộ trong các Animator Controller của quái
        private static readonly int[] AttackStateHashes =
        {
            Animator.StringToHash("SwipeAttack"),
            Animator.StringToHash("JumpAttack"),
            Animator.StringToHash("Mutant Swiping"),
            Animator.StringToHash("Jump Attack")
        };
        private static readonly int[] LocomotionStateHashes =
        {
            Animator.StringToHash("Walk"),
            Animator.StringToHash("Mutant Walking")
        };

        private static bool IsAttackState(int shortNameHash)
        {
            for (int i = 0; i < AttackStateHashes.Length; i++)
            {
                if (AttackStateHashes[i] == shortNameHash) return true;
            }
            return false;
        }

        private bool IsPlayingAttackAnimation()
        {
            if (animator == null || !animator.isActiveAndEnabled) return false;
            if (IsAttackState(animator.GetCurrentAnimatorStateInfo(0).shortNameHash)) return true;
            return animator.IsInTransition(0) && IsAttackState(animator.GetNextAnimatorStateInfo(0).shortNameHash);
        }

        private void CancelAttackIfBlocked(float scale)
        {
            if (!IsPlayingAttackAnimation()) return;
            if (!IsPlayerProtectedInElevator() && !IsPlayerConcealed() && HasClearLineOfSightToPlayer(scale)) return;
            CancelAttackAnimation();
        }

        private void CancelAttackAnimation()
        {
            if (animator == null || !animator.isActiveAndEnabled) return;

            animator.ResetTrigger(SwipeAttackHash);
            animator.ResetTrigger(JumpAttackHash);
            animator.speed = 1f;

            for (int i = 0; i < LocomotionStateHashes.Length; i++)
            {
                if (animator.HasState(0, LocomotionStateHashes[i]))
                {
                    // Chuyển ngay (không blend): khi quái đứng yên animator.speed chỉ còn 0.12
                    // nên một đoạn blend sẽ làm móng đứng hình giữa chừng xuyên qua cửa.
                    animator.Play(LocomotionStateHashes[i], 0, 0f);
                    return;
                }
            }
        }

        private void MoveTowards(Vector3 destination, float worldSpeed, float scale, float normalizedAnimSpeed)
        {
            if (animator != null) animator.speed = 1f;

            // 1. Đường đi chính bằng NavMeshAgent (mượt, không kẹt chỗ, tự rẽ qua cửa và hành lang)
            if (navAgent != null && navAgent.isActiveAndEnabled && navAgent.isOnNavMesh)
            {
                navAgent.speed = worldSpeed;
                navAgent.isStopped = false;

                repathTimer += Time.deltaTime;
                if (!hasIssuedDestination || (repathTimer >= 0.25f && (destination - lastIssuedNavDestination).sqrMagnitude > 0.16f))
                {
                    SetAgentDestination(destination);
                }

                Vector3 moveVel = navAgent.velocity;
                moveVel.y = 0f;
                Vector3 lookDir = moveVel.sqrMagnitude > 0.04f
                    ? moveVel.normalized
                    : (navAgent.steeringTarget - transform.position);
                lookDir.y = 0f;

                if (lookDir.sqrMagnitude > 0.002f)
                {
                    transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(lookDir.normalized), Time.deltaTime * 9f);
                }

                bool isActuallyMoving = moveVel.sqrMagnitude > 0.03f || navAgent.pathPending;
                animator.SetFloat(SpeedHash, isActuallyMoving ? normalizedAnimSpeed : 0f);
                if (animator != null)
                {
                    animator.speed = isActuallyMoving ? 1f : 0.12f;
                }

                // Kiểm tra chống kẹt (Anti-Stuck): nếu quá 1.8 giây không nhích nổi 0.15m -> đổi điểm tuần tra khác
                progressCheckTimer += Time.deltaTime;
                if (progressCheckTimer >= 0.45f)
                {
                    Vector3 moved = transform.position - lastProgressCheckPos;
                    moved.y = 0f;
                    if (moved.magnitude < 0.12f * scale)
                    {
                        stuckTimer += progressCheckTimer;
                        if (stuckTimer >= 1.8f)
                        {
                            stuckTimer = 0f;
                            if (currentState == MonsterState.Patrol || currentState == MonsterState.Investigate)
                            {
                                currentState = MonsterState.Patrol;
                                PickNextPatrolPoint();
                            }
                        }
                    }
                    else
                    {
                        stuckTimer = 0f;
                    }

                    lastProgressCheckPos = transform.position;
                    progressCheckTimer = 0f;
                }
                return;
            }

            // 2. Dự phòng nếu chưa đứng trên NavMesh: dùng tia cảm biến 3 hướng di chuyển thủ công
            Vector3 desiredMoveDir = destination - transform.position;
            desiredMoveDir.y = 0f;
            if (desiredMoveDir.sqrMagnitude <= 0.01f)
            {
                StopMovement();
                return;
            }
            desiredMoveDir.Normalize();

            Vector3 steeredDir = SteerWithWhiskerSensors(desiredMoveDir, worldSpeed, scale, out bool hardBlocked);
            if (hardBlocked)
            {
                StopMovement();
                if (currentState == MonsterState.Patrol || currentState == MonsterState.Investigate)
                {
                    currentState = MonsterState.Patrol;
                    PickNextPatrolPoint();
                }
                return;
            }

            animator.SetFloat(SpeedHash, normalizedAnimSpeed);
            transform.position += steeredDir * (worldSpeed * Time.deltaTime);
            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(steeredDir), Time.deltaTime * 8f);
        }

        private Vector3 SteerWithWhiskerSensors(Vector3 moveDir, float worldSpeed, float scale, out bool hardBlocked)
        {
            hardBlocked = false;
            Vector3 castOrigin = transform.position + Vector3.up * (0.95f * scale);
            float castRadius = 0.34f * scale;
            float lookAheadDist = Mathf.Max(0.95f * scale, worldSpeed * Time.deltaTime * 3.0f);

            if (!CheckObstacleInDirection(castOrigin, castRadius, moveDir, lookAheadDist, out Vector3 hitNormal, out _))
            {
                return moveDir;
            }

            // Phía trước có tường/vật cản: Bắn 2 tia râu cảm biến sang Trái (-45°) và Phải (+45°) để chọn hướng rẽ thông thoáng hơn
            Vector3 leftDir = (Quaternion.Euler(0f, -45f, 0f) * moveDir).normalized;
            Vector3 rightDir = (Quaternion.Euler(0f, 45f, 0f) * moveDir).normalized;
            float whiskerDist = lookAheadDist * 1.45f;

            bool leftBlocked = CheckObstacleInDirection(castOrigin, castRadius * 0.85f, leftDir, whiskerDist, out _, out float leftClearDist);
            bool rightBlocked = CheckObstacleInDirection(castOrigin, castRadius * 0.85f, rightDir, whiskerDist, out _, out float rightClearDist);

            if (!leftBlocked && rightBlocked)
            {
                return leftDir;
            }
            if (!rightBlocked && leftBlocked)
            {
                return rightDir;
            }
            if (!leftBlocked && !rightBlocked)
            {
                return leftClearDist >= rightClearDist ? leftDir : rightDir;
            }

            // Nếu cả 2 bên đều hẹp, trượt dọc theo mặt phẳng tường
            hitNormal.y = 0f;
            if (hitNormal.sqrMagnitude > 0.001f)
            {
                Vector3 slideDir = Vector3.ProjectOnPlane(moveDir, hitNormal.normalized);
                if (slideDir.sqrMagnitude > 0.05f)
                {
                    Vector3 normalizedSlide = slideDir.normalized;
                    if (!CheckObstacleInDirection(castOrigin, castRadius * 0.8f, normalizedSlide, lookAheadDist * 0.75f, out _, out _))
                    {
                        return normalizedSlide;
                    }
                }
            }

            hardBlocked = true;
            return moveDir;
        }

        private bool CheckObstacleInDirection(Vector3 origin, float shoulderWidth, Vector3 dir, float maxDist, out Vector3 normal, out float clearDist)
        {
            normal = Vector3.zero;
            clearDist = maxDist;

            // Sử dụng 3 tia Raycast song song (Giữa ngực + Vai trái + Vai phải) thay cho SphereCast bán kính lớn
            // để khi quái đứng sát tường trong phòng hẹp KHÔNG bị lỗi SphereCast chạm tường phía lưng ở khoảng cách 0!
            Vector3 rightPerp = new Vector3(dir.z, 0f, -dir.x).normalized * (shoulderWidth * 0.65f);
            bool found = false;

            for (int r = -1; r <= 1; r++)
            {
                Vector3 rayStart = origin + rightPerp * r;
                int hitCount = Physics.RaycastNonAlloc(rayStart, dir, obstacleHits, maxDist, ~0, QueryTriggerInteraction.Ignore);

                for (int i = 0; i < hitCount; i++)
                {
                    Collider c = obstacleHits[i].collider;
                    if (c == null || c == selfCollider || c.transform.IsChildOf(transform))
                    {
                        continue;
                    }
                    if (playerTransform != null && (c.transform == playerTransform || c.transform.IsChildOf(playerTransform)))
                    {
                        continue;
                    }
                    // Bỏ qua mặt sàn hoặc các mặt phẳng không hướng ngược chiều di chuyển
                    if (obstacleHits[i].normal.y > 0.65f || obstacleHits[i].distance <= 0.005f)
                    {
                        continue;
                    }
                    if (Vector3.Dot(obstacleHits[i].normal, dir) > -0.05f)
                    {
                        continue;
                    }
                    if (obstacleHits[i].distance < clearDist)
                    {
                        clearDist = obstacleHits[i].distance;
                        normal = obstacleHits[i].normal;
                        found = true;
                    }
                }
            }

            return found;
        }

        private void StopMovement()
        {
            if (animator != null)
            {
                animator.SetFloat(SpeedHash, 0f);
                // ParasiteMonsterController dùng Mutant Walking làm trạng thái mặc định, giảm tốc độ animation khi đứng nghỉ để không bị đi tại chỗ
                if (currentState != MonsterState.Attack && currentState != MonsterState.Dead)
                {
                    animator.speed = 0.08f;
                }
            }
            if (navAgent != null && navAgent.isActiveAndEnabled && navAgent.isOnNavMesh)
            {
                navAgent.isStopped = true;
            }
        }

        private void PickNextPatrolPoint()
        {
            stuckTimer = 0f;
            if (patrolPoints != null && patrolPoints.Length > 0)
            {
                Transform pt = patrolPoints[currentPatrolIndex % patrolPoints.Length];
                currentPatrolIndex++;
                if (pt != null)
                {
                    previousPatrolPoint = targetDestination;
                    SetAgentDestination(pt.position, forceRepath: true);
                    return;
                }
            }

            float scale = Mathf.Max(0.1f, transform.localScale.y);
            float longRangeDistSqr = (9.0f * scale) * (9.0f * scale);

            // 1. Ưu tiên chọn điểm tuần tra ở xa (> 9m) rồi dự phòng (> 4m) có đường NavMesh thông suốt (PathComplete)
            if (discoveredWaypoints.Count > 0)
            {
                int count = discoveredWaypoints.Count;
                int startIdx = Random.Range(0, count);

                for (int pass = 0; pass < 2; pass++)
                {
                    float minDistSqr = pass == 0 ? longRangeDistSqr : (3.5f * scale) * (3.5f * scale);
                    float minPrevSqr = pass == 0 ? (4.5f * scale) * (4.5f * scale) : (2.0f * scale) * (2.0f * scale);

                    for (int i = 0; i < count; i++)
                    {
                        Vector3 candidate = discoveredWaypoints[(startIdx + i) % count];
                        Vector3 diffFromCurrent = candidate - transform.position;
                        diffFromCurrent.y = 0f;
                        if (diffFromCurrent.sqrMagnitude < minDistSqr)
                        {
                            continue;
                        }

                        Vector3 diffFromPrev = candidate - previousPatrolPoint;
                        diffFromPrev.y = 0f;
                        if (diffFromPrev.sqrMagnitude < minPrevSqr)
                        {
                            continue;
                        }

                        if (!ElevatorController.IsNearAnyElevatorDoor(candidate, 4.5f) && IsPointReachableWithCompletePath(candidate))
                        {
                            previousPatrolPoint = targetDestination;
                            SetAgentDestination(candidate, forceRepath: true);
                            return;
                        }
                    }
                }
            }

            // 2. Dự phòng: Lấy mẫu điểm ngẫu nhiên ngay trên NavMesh xung quanh quái (bán kính 5m - 14m)
            for (int attempt = 0; attempt < 20; attempt++)
            {
                Vector2 rnd = Random.insideUnitCircle.normalized * Random.Range(5f * scale, 14f * scale);
                Vector3 probe = transform.position + new Vector3(rnd.x, 0f, rnd.y);
                if (NavMesh.SamplePosition(probe, out NavMeshHit navHit, 3f * scale, NavMesh.AllAreas) &&
                    Mathf.Abs(navHit.position.y - transform.position.y) < 1.5f * scale &&
                    !ElevatorController.IsNearAnyElevatorDoor(navHit.position, 4.5f) &&
                    IsPointReachableWithCompletePath(navHit.position))
                {
                    previousPatrolPoint = targetDestination;
                    SetAgentDestination(navHit.position, forceRepath: true);
                    return;
                }
            }

            // 3. Dự phòng cuối: Quét 16 tia Radar tìm lối thông thoáng
            Vector3 castOrigin = transform.position + Vector3.up * (0.95f * scale);
            float bestScore = -1f;
            Vector3 bestExitPoint = transform.position + transform.forward * (6f * scale);
            Vector3 dirToPrev = previousPatrolPoint - transform.position;
            dirToPrev.y = 0f;

            for (int a = 0; a < 16; a++)
            {
                float angle = a * 22.5f + Random.Range(-6f, 6f);
                Vector3 testDir = Quaternion.Euler(0f, angle, 0f) * Vector3.forward;
                CheckObstacleInDirection(castOrigin, 0.28f * scale, testDir, 32f * scale, out _, out float clearDist);

                float score = clearDist;
                if (dirToPrev.sqrMagnitude > 1f && Vector3.Dot(testDir, dirToPrev.normalized) > 0.65f)
                {
                    score *= 0.45f;
                }

                if (score > bestScore)
                {
                    bestScore = score;
                    float walkDist = Mathf.Clamp(clearDist * 0.82f, 4f * scale, 26f * scale);
                    bestExitPoint = transform.position + testDir * walkDist;
                }
            }

            if (NavMesh.SamplePosition(bestExitPoint, out NavMeshHit exitNavHit, 6f * scale, NavMesh.AllAreas))
            {
                bestExitPoint = exitNavHit.position;
            }

            previousPatrolPoint = targetDestination;
            SetAgentDestination(bestExitPoint, forceRepath: true);
        }

        private bool IsPointReachableWithCompletePath(Vector3 targetPt)
        {
            if (cachedNavPath == null)
            {
                cachedNavPath = new NavMeshPath();
            }

            if (navAgent != null && navAgent.isActiveAndEnabled && navAgent.isOnNavMesh)
            {
                if (navAgent.CalculatePath(targetPt, cachedNavPath))
                {
                    return cachedNavPath.status == NavMeshPathStatus.PathComplete;
                }
            }
            else if (NavMesh.CalculatePath(transform.position, targetPt, NavMesh.AllAreas, cachedNavPath))
            {
                return cachedNavPath.status == NavMeshPathStatus.PathComplete;
            }

            return false;
        }

        private bool IsPlayerProtectedInElevator()
        {
            if (playerTransform == null) return false;
            if (ElevatorManager.IsAnyElevatorTravelling) return true;
            if (playerController != null && playerController.IsElevatorLocked) return true;
            return ElevatorController.IsPlayerSafeInsideElevator(playerTransform.position);
        }

        private bool IsPlayerCloaked()
        {
            if (playerAbility == null && playerController != null)
            {
                playerAbility = playerController.GetComponent<DNAAbilitySystem>();
            }
            return playerAbility != null && playerAbility.IsCloaked;
        }

        // Kiểm tra trực tiếp mỗi lần (giống Trùm), không chỉ dựa vào sự kiện OnPlayerHiddenChanged:
        // quái bị tắt/bật lại (đệ của Trùm) lúc người chơi bật Tàng Hình sẽ lỡ mất sự kiện đó.
        private bool IsPlayerConcealed()
        {
            return isPlayerHidden ||
                   IsPlayerCloaked() ||
                   (playerController != null && playerController.IsHidden);
        }

        private bool CanSeePlayer(float scale)
        {
            if (playerTransform == null || IsPlayerConcealed() || IsPlayerProtectedInElevator())
            {
                return false;
            }

            // Không phát hiện người chơi ở tầng khác xuyên qua sàn/trần
            if (Mathf.Abs(playerTransform.position.y - transform.position.y) > 3.2f)
            {
                return false;
            }

            Vector3 toPlayer = playerTransform.position - transform.position;
            toPlayer.y = 0f;
            float maxSight = sightRange * scale;

            if (toPlayer.sqrMagnitude > maxSight * maxSight)
            {
                return false;
            }

            float angle = Vector3.Angle(transform.forward, toPlayer);
            if (angle > sightAngle * 0.5f)
            {
                return false;
            }

            return HasClearLineOfSightToPlayer(scale);
        }

        private bool HasClearLineOfSightToPlayer(float scale)
        {
            if (playerTransform == null || IsPlayerProtectedInElevator())
            {
                return false;
            }

            if (Mathf.Abs(playerTransform.position.y - transform.position.y) > 3.2f)
            {
                return false;
            }

            // Kiểm tra Line-of-Sight 2 chiều (từ thân quái -> người chơi VÀ ngược lại) để chống hoàn toàn lỗi
            // quái áp sát tường/cửa mỏng rồi nhìn xuyên mặt sau (backface) của MeshCollider.
            Vector3 flatToPlayer = playerTransform.position - transform.position;
            flatToPlayer.y = 0f;
            Vector3 backOffset = flatToPlayer.sqrMagnitude > 0.01f
                ? -flatToPlayer.normalized * (0.28f * scale)
                : Vector3.zero;

            Vector3 eyePos = transform.position + backOffset + Vector3.up * (1.35f * scale);
            Vector3 targetPos = playerTransform.position + Vector3.up * (1.35f * scale);

            if (IsSegmentBlockedByWorld(eyePos, targetPos))
            {
                return false;
            }

            if (IsSegmentBlockedByWorld(targetPos, eyePos))
            {
                return false;
            }

            return true;
        }

        private bool IsSegmentBlockedByWorld(Vector3 from, Vector3 to)
        {
            Vector3 rayDir = to - from;
            float dist = rayDir.magnitude;
            if (dist <= 0.02f)
            {
                return false;
            }

            int hitCount = Physics.RaycastNonAlloc(from, rayDir / dist, sightHits, dist, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < hitCount; i++)
            {
                Collider c = sightHits[i].collider;
                if (c == null || c == selfCollider || c.transform.IsChildOf(transform))
                {
                    continue;
                }
                if (playerTransform != null && (c.transform == playerTransform || c.transform.IsChildOf(playerTransform)))
                {
                    continue;
                }
                return true;
            }

            return false;
        }

        private void HandleNoiseHeard(Vector3 noisePos, float noiseRadius)
        {
            if (IsStunned || currentState == MonsterState.Dead || currentState == MonsterState.Chase || currentState == MonsterState.Attack)
            {
                return;
            }

            // Bỏ qua tiếng động từ tầng khác hoặc bên trong cabin thang máy đã đóng kín
            if (Mathf.Abs(noisePos.y - transform.position.y) > 3.2f)
            {
                return;
            }
            if (IsPlayerProtectedInElevator() || ElevatorController.IsPlayerSafeInsideElevator(noisePos))
            {
                return;
            }
            // Đang Tàng Hình: tiếng bước chân/đáp đất phát ra ngay chỗ người chơi không dẫn quái tới được
            if (IsPlayerCloaked() && playerTransform != null &&
                (noisePos - playerTransform.position).sqrMagnitude <= 1.5f * 1.5f)
            {
                return;
            }

            float effectiveRadius = noiseRadius * hearingMultiplier;
            if ((noisePos - transform.position).sqrMagnitude <= effectiveRadius * effectiveRadius)
            {
                stateTimer = 0f;
                currentState = MonsterState.Investigate;
                SetAgentDestination(noisePos, forceRepath: true);
            }
        }

        /// <summary>Trùm gọi đệ: chạy tới vị trí được báo (bỏ qua nếu đang choáng / chết / đang rượt đuổi sẵn).</summary>
        public void AlertToPosition(Vector3 alertPos)
        {
            if (!isActiveAndEnabled || IsStunned || currentState == MonsterState.Dead ||
                currentState == MonsterState.Chase || currentState == MonsterState.Attack)
            {
                return;
            }
            if (IsPlayerConcealed() || IsPlayerProtectedInElevator()) return;

            stateTimer = 0f;
            currentState = MonsterState.Investigate;
            SetAgentDestination(alertPos, forceRepath: true);
        }

        private void HandlePlayerHiddenChanged(bool hidden)
        {
            isPlayerHidden = hidden;

            if (!hidden)
            {
                sawPlayerHide = false;
                return;
            }

            // GDD Bảng 8.10: Nếu quái đang nhìn thấy người chơi lúc chui vào tủ/gầm giường -> ghi nhớ để tới lôi ra
            if (currentState != MonsterState.Dead && HidingSpot.ActivePlayerHidingSpot != null && playerTransform != null)
            {
                float scale = Mathf.Max(0.5f, transform.localScale.y);
                bool closeOrChasing = currentState == MonsterState.Chase || currentState == MonsterState.Attack;
                if (closeOrChasing && HasClearLineOfSightToPlayer(scale))
                {
                    sawPlayerHide = true;
                    witnessedHidingPos = HidingSpot.ActivePlayerHidingSpot.transform.position;
                    currentState = MonsterState.Chase;
                    SetAgentDestination(witnessedHidingPos, forceRepath: true);
                }
            }
        }

        private void HandleUVLightUpdated(bool isUVActive, Transform lightTransform, float range, float spotAngle)
        {
            if (variant != MonsterVariant.Infiltrator_Floor2 || lightTransform == null)
            {
                isRevealedByUV = true;
                return;
            }

            if (!isUVActive || IsPlayerProtectedInElevator())
            {
                isRevealedByUV = false;
                return;
            }

            float scale = Mathf.Max(0.5f, transform.localScale.y);
            Vector3 monsterTarget = transform.position + Vector3.up * (0.95f * scale);
            Vector3 toMonster = monsterTarget - lightTransform.position;
            float distSqr = toMonster.sqrMagnitude;
            if (distSqr > range * range)
            {
                isRevealedByUV = false;
                return;
            }

            float angle = Vector3.Angle(lightTransform.forward, toMonster);
            bool inCone = angle <= spotAngle * 0.62f;
            if (inCone)
            {
                // Kiểm tra vật cản tường 2 chiều chắn tia đèn UV để không soi xuyên tường hoặc cửa thang máy
                bool blockedByWall = IsSegmentBlockedByWorld(lightTransform.position, monsterTarget) ||
                                     IsSegmentBlockedByWorld(monsterTarget, lightTransform.position);

                if (!blockedByWall)
                {
                    if (!isRevealedByUV && uvRevealLingerTimer <= 0f && Time.time - lastUvRevealAlertTime > 4.0f && currentState != MonsterState.Dead)
                    {
                        lastUvRevealAlertTime = Time.time;
                        AudioManager.Instance.PlayMonsterAlert(transform.position, isInfiltrator: true);
                    }
                    isRevealedByUV = true;
                    uvRevealLingerTimer = uvRevealLingerSeconds;
                    return;
                }
            }

            isRevealedByUV = false;
        }

        private void UpdateInfiltratorVisibility()
        {
            if (variant != MonsterVariant.Infiltrator_Floor2 || meshRenderers == null)
            {
                return;
            }

            if (!infiltratorMaterialsReady)
            {
                InitializeInfiltratorMaterials();
            }

            if (!isRevealedByUV && uvRevealLingerTimer > 0f)
            {
                uvRevealLingerTimer = Mathf.Max(0f, uvRevealLingerTimer - Time.deltaTime);
            }

            // Quái lọt vào khung hình camera an ninh thì hiện rõ và phát sáng giống như đang bị đèn UV chiếu vào
            bool revealedByCctv = SecurityCameraSystem.IsCctvRevealActive;
            bool revealedByLight = isRevealedByUV || uvRevealLingerTimer > 0f || revealedByCctv;
            bool forceSolid = currentState == MonsterState.Attack || currentState == MonsterState.Dead;

            float targetAlpha;
            if (revealedByLight || forceSolid)
            {
                targetAlpha = 1f;
            }
            else
            {
                targetAlpha = infiltratorCloakAlpha;
            }

            // Trên camera an ninh: đổi màu ngay lập tức, không hiện dần (tránh quái bị tối đen lúc mới chuyển camera)
            float dt = currentState == MonsterState.Dead || revealedByCctv ? 1f : Mathf.Min(1f, Time.deltaTime * infiltratorFadeSpeed);
            currentInfiltratorAlpha = Mathf.MoveTowards(currentInfiltratorAlpha, targetAlpha, dt);

            bool uvGlow = revealedByLight && currentState != MonsterState.Dead;
            if (!hasAppliedInfiltratorVisuals ||
                Mathf.Abs(currentInfiltratorAlpha - lastAppliedInfiltratorAlpha) > 0.002f ||
                uvGlow != lastAppliedInfiltratorUvGlow)
            {
                hasAppliedInfiltratorVisuals = true;
                lastAppliedInfiltratorAlpha = currentInfiltratorAlpha;
                lastAppliedInfiltratorUvGlow = uvGlow;
                ApplyInfiltratorVisuals(currentInfiltratorAlpha, uvGlow);
            }
        }

        private void ApplyInfiltratorVisuals(float alpha, bool uvGlowActive)
        {
            bool castShadows = alpha >= 0.55f;
            if (meshRenderers != null)
            {
                for (int i = 0; i < meshRenderers.Length; i++)
                {
                    if (meshRenderers[i] != null)
                    {
                        meshRenderers[i].enabled = alpha > 0.015f;
                        meshRenderers[i].shadowCastingMode = castShadows
                            ? UnityEngine.Rendering.ShadowCastingMode.On
                            : UnityEngine.Rendering.ShadowCastingMode.Off;
                    }
                }
            }

            for (int i = 0; i < infiltratorClonedMaterials.Count; i++)
            {
                Material mat = infiltratorClonedMaterials[i];
                if (mat == null) continue;

                Color col = infiltratorBaseColors[i];
                col.a = alpha;

                if (mat.HasProperty(BaseColorId)) mat.SetColor(BaseColorId, col);
                if (mat.HasProperty(ColorId)) mat.SetColor(ColorId, col);

                if (mat.HasProperty(ZWriteId))
                {
                    mat.SetFloat(ZWriteId, alpha >= 0.92f ? 1f : 0f);
                }

                if (mat.HasProperty(EmissionColorId))
                {
                    if (uvGlowActive)
                    {
                        mat.EnableKeyword("_EMISSION");
                        mat.SetColor(EmissionColorId, uvRevealEmissionColor * (alpha * 0.65f));
                    }
                    else
                    {
                        mat.SetColor(EmissionColorId, Color.black);
                    }
                }
            }
        }

        public void ApplyStun(float duration)
        {
            if (IsDead || duration <= 0f)
            {
                return;
            }

            stunTimer = Mathf.Max(stunTimer, duration);

            StopMovement();

            if (animator != null)
            {
                animator.ResetTrigger(SwipeAttackHash);
                animator.ResetTrigger(JumpAttackHash);
                animator.speed = 0f;
            }
        }

        public void TakeDamage(float damage)
        {
            if (currentState == MonsterState.Dead)
            {
                return;
            }

            currentHealth -= damage;
            if (currentHealth <= 0f)
            {
                Die();
            }
            else
            {
                currentState = MonsterState.Chase;
            }
        }

        private void Die()
        {
            stunTimer = 0f;
            currentState = MonsterState.Dead;
            if (idleLoopSource != null && idleLoopSource.isPlaying) idleLoopSource.Stop();
            if (AudioManager.HasInstance && deathSound != null)
            {
                AudioManager.Instance.Play3D(deathSound, transform.position, 0.88f, 2.0f, 26f, 0.95f, 1.05f);
            }
            StopMovement();

            // Tắt NavMeshAgent khi chết để Agent không giữ/nâng lơ lửng xác quái và không cản đường
            if (navAgent != null)
            {
                navAgent.enabled = false;
            }

            // Hạ thấp CapsuleCollider để người chơi bước qua được nhưng vẫn ngắm giữ [Chuột Trái 2s] hấp thụ DNA dễ dàng
            if (selfCollider is CapsuleCollider cap)
            {
                cap.height = 0.45f;
                cap.radius = 0.35f;
                cap.center = new Vector3(0f, 0.22f, 0f);
            }

            float scale = Mathf.Max(0.1f, transform.localScale.y);
            hasDeadFloorY = TrySampleFloorY(transform.position, scale, out deadFloorY);
            BeginCorpseFloorCalibration(4f);

            if (meshRenderers != null)
            {
                for (int i = 0; i < meshRenderers.Length; i++)
                {
                    if (meshRenderers[i] is SkinnedMeshRenderer smr)
                    {
                        smr.updateWhenOffscreen = true;
                    }
                }
            }

            if (animator != null) animator.speed = 1f;
            animator.SetBool(IsDeadHash, true);
            UpdateInfiltratorVisibility();

            // GDD 6.3: Xác quái phát sáng mạch DNA đỏ để người chơi giữ Chuột Trái 2s hấp thụ
            CreateRedDnaGlow();

            // GDD SB5: Lần đầu hạ Kẻ Bò Trườn ở Tầng 1 tự kích hoạt sự kiện ký sinh nếu người chơi chưa có năng lực nào
            if (triggersParasiteEvent && variant == MonsterVariant.Crawler_Floor1 && playerTransform != null)
            {
                DNAAbilitySystem dna = playerTransform.GetComponent<DNAAbilitySystem>();
                if (dna != null && dna.TryTriggerFirstParasiteEvent())
                {
                    MarkDnaAbsorbed();
                }
            }
        }

        private void CreateRedDnaGlow()
        {
            if (isDnaAbsorbed || dnaRedGlowLight != null) return;
            GameObject glowObj = new GameObject("DNA_RedGlow");
            glowObj.transform.SetParent(transform, false);
            glowObj.transform.localPosition = new Vector3(0f, 0.45f, 0f);
            dnaRedGlowLight = glowObj.AddComponent<Light>();
            dnaRedGlowLight.type = LightType.Point;
            dnaRedGlowLight.color = new Color(1.0f, 0.14f, 0.18f, 1f);
            dnaRedGlowLight.range = 2.6f;
            dnaRedGlowLight.intensity = 1.8f;
            dnaRedGlowLight.shadows = LightShadows.None;
        }

        public void MarkDnaAbsorbed()
        {
            isDnaAbsorbed = true;
            if (dnaRedGlowLight != null)
            {
                dnaRedGlowLight.enabled = false;
            }
        }

        public void RestoreFromCheckpoint(
            Vector3 savedPos,
            Quaternion savedRot,
            float savedHp,
            bool savedDead,
            bool savedAbsorbed,
            bool savedActive)
        {
            gameObject.SetActive(savedActive);
            stunTimer = 0f;
            sawPlayerHide = false;
            lostSightTimer = 0f;
            stateTimer = 0f;
            isPlayerHidden = false;
            isRevealedByUV = false;
            uvRevealLingerTimer = 0f;
            hasAppliedInfiltratorVisuals = false;
            hasIssuedDestination = false;
            stuckTimer = 0f;
            currentHealth = Mathf.Clamp(savedHp, 0f, maxHealth);
            isDnaAbsorbed = savedAbsorbed;

            if (!savedDead)
            {
                currentState = MonsterState.Patrol;
                hasDeadFloorY = false;

                if (selfCollider is CapsuleCollider cap)
                {
                    cap.height = initialCapsuleHeight;
                    cap.radius = initialCapsuleRadius;
                    cap.center = initialCapsuleCenter;
                }

                if (dnaRedGlowLight != null)
                {
                    dnaRedGlowLight.enabled = false;
                }

                if (animator != null)
                {
                    animator.speed = 1f;
                    animator.SetBool(IsDeadHash, false);
                    animator.SetFloat(SpeedHash, 0f);
                    // Quái đang tắt (ví dụ Bóng Ma chờ người chơi vào phòng bảo vệ) thì không gọi được Animator
                    if (animator.isActiveAndEnabled)
                    {
                        animator.Rebind();
                        animator.Update(0f);
                    }
                }

                if (navAgent != null && !savedActive)
                {
                    // Quái đang ẩn (đệ của Trùm trước khi Trùm thức): Agent chưa nằm trên NavMesh nên chỉ đặt lại vị trí
                    navAgent.enabled = true;
                    transform.position = savedPos;
                }
                else if (navAgent != null)
                {
                    navAgent.enabled = true;
                    if (NavMesh.SamplePosition(savedPos, out NavMeshHit navHit, 4.0f, NavMesh.AllAreas))
                    {
                        navAgent.Warp(navHit.position);
                    }
                    else
                    {
                        transform.position = savedPos;
                    }
                    navAgent.ResetPath();
                    navAgent.isStopped = false;
                }
                else
                {
                    transform.position = savedPos;
                }

                transform.rotation = savedRot;
                lastProgressCheckPos = transform.position;
                if (variant == MonsterVariant.Infiltrator_Floor2)
                {
                    currentInfiltratorAlpha = infiltratorCloakAlpha;
                    ApplyInfiltratorVisuals(currentInfiltratorAlpha, false);
                }
                UpdateInfiltratorVisibility();

                if (idleLoopSource != null && savedActive && !idleLoopSource.isPlaying)
                {
                    idleLoopSource.Play();
                }

                if (savedActive)
                {
                    PickNextPatrolPoint();
                }
            }
            else
            {
                currentState = MonsterState.Dead;
                if (navAgent != null) navAgent.enabled = false;
                if (idleLoopSource != null && idleLoopSource.isPlaying) idleLoopSource.Stop();
                transform.SetPositionAndRotation(savedPos, savedRot);

                // Tải khe lưu vào Scene mới: quái chưa từng chạy Die() nên phải dựng lại tư thế xác
                // (va chạm thấp, hoạt ảnh nằm, đèn DNA) giống hệt lúc chết.
                if (selfCollider is CapsuleCollider cap)
                {
                    cap.height = 0.45f;
                    cap.radius = 0.35f;
                    cap.center = new Vector3(0f, 0.22f, 0f);
                }

                float scale = Mathf.Max(0.1f, transform.localScale.y);
                hasDeadFloorY = TrySampleFloorY(transform.position, scale, out deadFloorY);
                BeginCorpseFloorCalibration(1.5f);

                if (animator != null && savedActive && animator.isActiveAndEnabled)
                {
                    animator.speed = 1f;
                    animator.SetFloat(SpeedHash, 0f);
                    animator.SetBool(IsDeadHash, true);
                    // Tua nhanh để hoạt ảnh ngã chạy xong ngay, không thấy quái đứng rồi mới ngã
                    for (int i = 0; i < 24; i++)
                    {
                        animator.Update(0.25f);
                    }
                }

                if (!savedAbsorbed && dnaRedGlowLight == null)
                {
                    CreateRedDnaGlow();
                }
                if (dnaRedGlowLight != null)
                {
                    dnaRedGlowLight.enabled = !savedAbsorbed;
                }
                if (variant == MonsterVariant.Infiltrator_Floor2)
                {
                    currentInfiltratorAlpha = 1f;
                    ApplyInfiltratorVisuals(1f, false);
                }
            }
        }

        public string GetInteractPrompt()
        {
            if (currentState != MonsterState.Dead || isDnaAbsorbed)
            {
                return string.Empty;
            }

            string abilityName = DNAAbilitySystem.GetAbilityDisplayName(AbilityReward);
            return $"[Giữ Chuột Trái 2s] Hấp thụ DNA: {abilityName}";
        }

        public void Interact(GameObject interactor)
        {
            // Hấp thụ DNA được xử lý bằng Giữ Chuột Trái 2 giây qua InteractionRaycast + DNAAbilitySystem (GDD Hình 6.1)
            if (CanBeAbsorbed)
            {
                EvoDNA.UI.GameHUDManager.Instance.ShowNotification("Hãy đứng gần (<= 1.5m) và GIỮ CHUỘT TRÁI 2 giây để hấp thụ DNA!", 2.2f);
            }
        }
    }
}
