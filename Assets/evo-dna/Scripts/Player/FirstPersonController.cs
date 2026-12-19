using UnityEngine;
using UnityEngine.InputSystem;
using EvoDNA.Audio;
using EvoDNA.Systems;
using EvoDNA.UI;

namespace EvoDNA.Player
{
    [DefaultExecutionOrder(-50)]
    [RequireComponent(typeof(CharacterController))]
    public class FirstPersonController : MonoBehaviour
    {
        [Header("World Scale Synchronization (Chuẩn Unity 1x = 1.0)")]
        [SerializeField] private float playerWorldScale = 1f;

        [Header("References")]
        [SerializeField] private Transform cameraRoot;

        [Header("Movement Settings (GDD Table 6.2 - Base 1m Scale)")]
        [SerializeField] private float walkSpeed = 3.5f;
        [SerializeField] private float sprintSpeed = 6.0f;
        [SerializeField] private float crouchSpeed = 1.8f;
        [SerializeField] private float heavyDragSpeed = 1.75f;
        [SerializeField] private float jumpHeight = 0.9f;
        [SerializeField] private float gravity = -19.62f;

        [Header("Stamina Settings (GDD)")]
        [SerializeField] private float maxStamina = 100f;
        [SerializeField] private float staminaDrainPerSecond = 24f;
        [SerializeField] private float staminaRegenPerSecond = 18f;
        [SerializeField] private float staminaExhaustThreshold = 15f;

        private const float MinimumStandingHeight = 2.15f;
        private const float MinimumCrouchingHeight = 1.15f;

        [Header("Character Proportions (GDD Table 6.2)")]
        [SerializeField] private float standingHeight = 2.15f;
        [SerializeField] private float crouchingHeight = 1.15f;
        [SerializeField] private float standingEyeRatio = 0.93f;
        [SerializeField] private float crouchingEyeRatio = 0.85f;
        [SerializeField] private float characterRadius = 0.32f;
        [SerializeField] private float crouchTransitionSpeed = 10f;

        [Header("Camera Look, Head-bob & Shake")]
        [SerializeField] private float mouseSensitivity = 0.15f;
        [SerializeField] private bool invertMouseY = false;
        [SerializeField] private float maxLookAngle = 85f;
        [SerializeField] private float headBobFrequency = 9.5f;
        [SerializeField] private float headBobAmplitude = 0.032f;

        [Header("Stealth & Noise Radius (GDD Table 6.2)")]
        [SerializeField] private float crouchNoiseRadius = 2f;
        [SerializeField] private float walkNoiseRadius = 6f;
        [SerializeField] private float sprintNoiseRadius = 14f;
        [SerializeField] private float jumpLandNoiseRadius = 8f;
        [SerializeField] private float noiseInterval = 0.35f;

        private CharacterController controller;
        private PlayerHealth playerHealth;
        private Vector3 velocity;
        private float verticalRotation;
        private float noiseTimer;
        private float footstepTimer;

        // Stamina
        private float currentStamina;
        private bool isStaminaExhausted;

        // Dash Burst + Speed Boost (GDD Table 6.4)
        private bool isDashBursting;
        private Vector3 dashBurstDir;
        private float dashBurstRemaining;
        private float dashBurstSpeed;
        private float dashSpeedMultiplier = 1f;
        private float dashBoostEndTime;

        // Sprint 4: Đẩy lùi (đòn vồ Trùm) & Ngã (cú húc Trùm)
        private Vector3 knockbackVelocity;
        private float knockbackRemaining;
        private float knockdownEndTime;
        public bool IsKnockedDown => Time.time < knockdownEndTime;

        // Head-bob & Camera Shake
        private float bobTimer;
        private float baseCamEyeY;
        private float shakeTimer;
        private float shakeDuration;
        private float shakeMagnitude;

        // State locks
        private bool isMovementLocked;
        private bool isElevatorLocked;
        private bool isHidden;
        private bool isDraggingHeavyProp;
        private bool isHealingLock;
        private bool isAbsorbingLock;
        private bool wasGroundedLastFrame = true;

        // Lưới an toàn chống rơi ngoài map / khe hở cầu thang (Zero-GC)
        private const float VoidFallMinDropNoGround = 7.5f;
        private const float VoidFallMaxDuration = 2.2f;
        private const float VoidFallFallbackDrop = 10.0f;
        private const float SafeSampleInterval = 0.30f;
        private const float SafeSampleMinMoveSqr = 0.36f;
        private readonly RaycastHit[] fallSafetyHits = new RaycastHit[8];
        private Vector3 lastSafeGroundedPos;
        private Vector3 prevSafeGroundedPos;
        private bool hasPrevSafePos;
        private float nextSafeSampleTime;
        private float continuousFallTime;
        private float fallStartY;
        private float lastVoidRecoveryTime = -10f;

        public bool IsHidden => isHidden;
        public bool IsElevatorLocked => isElevatorLocked;
        public bool IsCrouching { get; private set; }
        public bool IsSprinting { get; private set; }
        public bool IsDraggingHeavyProp => isDraggingHeavyProp;
        public bool IsDashInvulnerable => isDashBursting;
        public bool IsDashActive => isDashBursting || (dashBoostEndTime > 0f && Time.time <= dashBoostEndTime);
        public float CurrentStamina => currentStamina;
        public float MaxStamina => maxStamina;
        public float MouseSensitivity => mouseSensitivity;
        public bool InvertMouseY => invertMouseY;
        public Transform CameraRoot => cameraRoot;
        public float PlayerWorldScale => playerWorldScale;

        private void Awake()
        {
            playerWorldScale = Mathf.Max(0.1f, playerWorldScale);
            transform.localScale = Vector3.one * playerWorldScale;
            currentStamina = maxStamina;

            // Đảm bảo chiều cao nhân vật & tầm mắt đủ cao ngay cả khi Scene cũ đang serialize giá trị thấp
            if (standingHeight < MinimumStandingHeight) standingHeight = MinimumStandingHeight;
            if (crouchingHeight < MinimumCrouchingHeight) crouchingHeight = MinimumCrouchingHeight;
            standingEyeRatio = Mathf.Clamp(standingEyeRatio, 0.80f, 0.96f);
            crouchingEyeRatio = Mathf.Clamp(crouchingEyeRatio, 0.75f, 0.92f);

            controller = GetComponent<CharacterController>();
            playerHealth = GetComponent<PlayerHealth>();

            if (controller != null)
            {
                controller.height = standingHeight;
                controller.radius = characterRadius;
                controller.center = new Vector3(0f, standingHeight * 0.5f, 0f);
                controller.stepOffset = 0.4f;
            }

            if (cameraRoot == null && Camera.main != null)
            {
                cameraRoot = Camera.main.transform;
            }

            baseCamEyeY = standingHeight * standingEyeRatio;
            if (cameraRoot != null)
            {
                cameraRoot.localPosition = new Vector3(0f, baseCamEyeY, 0f);
            }
        }

        private void OnEnable()
        {
            GameEvents.OnPlayerDamaged += HandlePlayerDamaged;
        }

        private void OnDisable()
        {
            GameEvents.OnPlayerDamaged -= HandlePlayerDamaged;
        }

        private void Start()
        {
            ResetFallSafetyToCurrentPosition();
            GameEvents.RaisePlayerStaminaChanged(currentStamina, maxStamina);
        }

        private void HandlePlayerDamaged(float dmg)
        {
            TriggerCameraShake(0.3f, 0.085f);
        }

        private void Update()
        {
            if (GameFlowManager.IsGameplayBlocked)
            {
                return;
            }

            if (isMovementLocked || isAbsorbingLock || isElevatorLocked)
            {
                continuousFallTime = 0f;
                fallStartY = transform.position.y;
                HandleLook();
                UpdateCameraEffects(false, 1f);
                return;
            }

            // Sprint 4: Đang bị đẩy lùi / ngã -> không điều khiển di chuyển, vẫn nhìn được
            if (knockbackRemaining > 0f || IsKnockedDown)
            {
                HandleLook();
                UpdateKnockback();
                UpdateCameraEffects(false, 1f);
                UpdateFallSafetyNet();
                return;
            }

            HandleLook();
            HandleMovement();
            UpdateFallSafetyNet();
        }

        private void HandleLook()
        {
            if (Cursor.lockState != CursorLockMode.Locked || cameraRoot == null)
            {
                return;
            }

            Mouse mouse = Mouse.current;
            if (mouse == null)
            {
                return;
            }

            Vector2 delta = mouse.delta.ReadValue() * mouseSensitivity;
            float ySign = invertMouseY ? 1f : -1f;
            verticalRotation += delta.y * ySign;

            float pitchLimit = isHidden ? 38f : maxLookAngle;
            verticalRotation = Mathf.Clamp(verticalRotation, -pitchLimit, pitchLimit);

            cameraRoot.localRotation = Quaternion.Euler(verticalRotation, 0f, 0f);
            transform.Rotate(Vector3.up * delta.x);
        }

        private void HandleMovement()
        {
            Keyboard kb = Keyboard.current;
            if (kb == null)
            {
                return;
            }

            float scaleFactor = Mathf.Max(1f, transform.localScale.y);
            bool grounded = controller.isGrounded;

            // Tiếng tiếp đất sau khi nhảy (GDD: bán kính 8m)
            if (grounded && !wasGroundedLastFrame && velocity.y < -3.5f * scaleFactor)
            {
                AudioManager.Instance.PlayJumpLand();
                GameEvents.RaiseNoiseEmitted(transform.position, jumpLandNoiseRadius * scaleFactor);
            }
            wasGroundedLastFrame = grounded;

            if (grounded && velocity.y < 0f)
            {
                velocity.y = -2f * scaleFactor;
            }

            // 1. Nếu đang trong cú lao 4m của năng lực Dash (0.3s)
            if (isDashBursting)
            {
                float step = Mathf.Min(Time.deltaTime, dashBurstRemaining);
                dashBurstRemaining -= Time.deltaTime;
                controller.Move(dashBurstDir * (dashBurstSpeed * scaleFactor * step));
                if (dashBurstRemaining <= 0f)
                {
                    isDashBursting = false;
                }
                velocity.y += (gravity * scaleFactor) * Time.deltaTime;
                controller.Move(velocity * Time.deltaTime);
                UpdateCameraEffects(true, 1.5f);
                return;
            }

            float moveX = 0f;
            float moveZ = 0f;
            if (kb.dKey.isPressed) moveX += 1f;
            if (kb.aKey.isPressed) moveX -= 1f;
            if (kb.wKey.isPressed) moveZ += 1f;
            if (kb.sKey.isPressed) moveZ -= 1f;

            bool wantsCrouch = !isDraggingHeavyProp && (kb.leftCtrlKey.isPressed || kb.cKey.isPressed);
            if (!wantsCrouch && IsCrouching && !CanStandUp(scaleFactor))
            {
                wantsCrouch = true;
            }
            IsCrouching = wantsCrouch;

            bool isMovingInput = Mathf.Abs(moveX) > 0.01f || Mathf.Abs(moveZ) > 0.01f;
            bool hasDashFreeStamina = Time.time <= dashBoostEndTime;
            bool canSprint = !IsCrouching && !isDraggingHeavyProp && !isHealingLock && isMovingInput &&
                             (hasDashFreeStamina || (!isStaminaExhausted && currentStamina > 0.5f));
            IsSprinting = canSprint && kb.leftShiftKey.isPressed;

            // Cập nhật thể lực (Stamina)
            float prevStamina = currentStamina;
            if (IsSprinting && !hasDashFreeStamina)
            {
                currentStamina = Mathf.Max(0f, currentStamina - staminaDrainPerSecond * Time.deltaTime);
                if (currentStamina <= 0.1f)
                {
                    isStaminaExhausted = true;
                }
            }
            else if (currentStamina < maxStamina)
            {
                currentStamina = Mathf.Min(maxStamina, currentStamina + staminaRegenPerSecond * Time.deltaTime);
                if (isStaminaExhausted && currentStamina >= staminaExhaustThreshold)
                {
                    isStaminaExhausted = false;
                }
            }

            if (!Mathf.Approximately(prevStamina, currentStamina))
            {
                GameEvents.RaisePlayerStaminaChanged(currentStamina, maxStamina);
            }
            AudioManager.Instance.SetPlayerExhausted(isStaminaExhausted);

            // Chiều cao CharacterController & tầm mắt đồng bộ theo standingHeight / crouchingHeight
            float targetHeight = IsCrouching ? crouchingHeight : standingHeight;
            controller.height = Mathf.Lerp(controller.height, targetHeight, Time.deltaTime * crouchTransitionSpeed);
            controller.center = new Vector3(0f, controller.height * 0.5f, 0f);
            float targetEyeY = IsCrouching ? (crouchingHeight * crouchingEyeRatio) : (standingHeight * standingEyeRatio);
            baseCamEyeY = Mathf.Lerp(baseCamEyeY, targetEyeY, Time.deltaTime * crouchTransitionSpeed);

            if (Time.time > dashBoostEndTime)
            {
                dashSpeedMultiplier = 1f;
            }

            float currentSpeed = walkSpeed;
            if (isDraggingHeavyProp)
            {
                currentSpeed = heavyDragSpeed;
            }
            else if (IsCrouching)
            {
                currentSpeed = crouchSpeed;
            }
            else if (IsSprinting)
            {
                currentSpeed = sprintSpeed;
                // GDD Bảng 6.2: Máu <= 30 HP giảm 20% tốc độ chạy
                if (playerHealth != null && playerHealth.IsLowHealth)
                {
                    currentSpeed *= 0.8f;
                }
            }

            Vector3 moveDir = (transform.right * moveX + transform.forward * moveZ).normalized;
            float speedMul = isDraggingHeavyProp ? 1f : dashSpeedMultiplier;
            controller.Move(moveDir * (currentSpeed * speedMul * scaleFactor * Time.deltaTime));

            // Nhảy (không nhảy được khi đang cúi hoặc kéo vật nặng)
            if (grounded && kb.spaceKey.wasPressedThisFrame && !IsCrouching && !isDraggingHeavyProp && !isHealingLock)
            {
                velocity.y = Mathf.Sqrt(jumpHeight * scaleFactor * -2f * (gravity * scaleFactor));
            }

            velocity.y += (gravity * scaleFactor) * Time.deltaTime;
            controller.Move(velocity * Time.deltaTime);

            float bobFactor = IsSprinting ? 1.45f : (IsCrouching ? 0.55f : 1.0f);
            UpdateCameraEffects(grounded && moveDir.sqrMagnitude > 0.1f, bobFactor);

            // Phát tiếng động theo GDD (Cúi 2m | Đi bộ 6m | Chạy 14m) + Tiếng bước chân
            if (grounded && moveDir.sqrMagnitude > 0.1f)
            {
                footstepTimer -= Time.deltaTime;
                if (footstepTimer <= 0f)
                {
                    footstepTimer = IsSprinting ? 0.34f : (IsCrouching ? 0.66f : 0.48f);
                    AudioManager.Instance.PlayFootstep(IsSprinting, IsCrouching);
                }

                noiseTimer -= Time.deltaTime;
                if (noiseTimer <= 0f)
                {
                    noiseTimer = noiseInterval;
                    float radius = IsSprinting ? sprintNoiseRadius : (IsCrouching ? crouchNoiseRadius : walkNoiseRadius);
                    GameEvents.RaiseNoiseEmitted(transform.position, radius * scaleFactor);
                }
            }
            else
            {
                footstepTimer = Mathf.Min(footstepTimer, 0.12f);
            }
        }

        private bool CanStandUp(float scaleFactor)
        {
            Vector3 headCheckOrigin = transform.position + Vector3.up * (crouchingHeight * scaleFactor);
            float checkDist = (standingHeight - crouchingHeight) * scaleFactor;
            return !Physics.SphereCast(headCheckOrigin, characterRadius * 0.85f * scaleFactor, Vector3.up, out _, checkDist, ~0, QueryTriggerInteraction.Ignore);
        }

        private void UpdateCameraEffects(bool isMovingOnGround, float bobSpeedFactor)
        {
            if (cameraRoot == null) return;

            float bobOffsetY = 0f;
            float bobOffsetX = 0f;
            if (isMovingOnGround && !isHidden)
            {
                bobTimer += Time.deltaTime * headBobFrequency * bobSpeedFactor;
                bobOffsetY = Mathf.Sin(bobTimer) * headBobAmplitude * bobSpeedFactor;
                bobOffsetX = Mathf.Cos(bobTimer * 0.5f) * headBobAmplitude * 0.45f * bobSpeedFactor;
            }
            else
            {
                bobTimer = 0f;
            }

            Vector3 shakeOffset = Vector3.zero;
            if (shakeTimer > 0f)
            {
                shakeTimer = Mathf.Max(0f, shakeTimer - Time.deltaTime);
                float strength = (shakeDuration > 0.001f ? (shakeTimer / shakeDuration) : 0f) * shakeMagnitude;
                shakeOffset = new Vector3(
                    Random.Range(-strength, strength),
                    Random.Range(-strength, strength),
                    0f);
            }

            Vector3 targetPos = new Vector3(bobOffsetX, baseCamEyeY + bobOffsetY, 0f) + shakeOffset;
            cameraRoot.localPosition = Vector3.Lerp(cameraRoot.localPosition, targetPos, Time.deltaTime * 18f);
        }

        public void TriggerCameraShake(float duration = 0.3f, float magnitude = 0.08f)
        {
            shakeDuration = Mathf.Max(0.05f, duration);
            shakeMagnitude = shakeTimer > 0f ? Mathf.Max(shakeMagnitude, magnitude) : magnitude;
            shakeTimer = shakeDuration;
        }

        /// <summary>
        /// GDD Bảng 6.4 - Lướt nhanh (Dash):
        /// Lao 4m trong 0.3s (bất tử lúc lao), sau đó tăng tốc 1.5x tốc độ chạy trong 3s không tốn thể lực.
        /// </summary>
        public void TriggerDashBurst(float burstDistance, float burstDuration, float postSpeedMultiplier, float postBoostDuration)
        {
            Keyboard kb = Keyboard.current;
            Vector3 dir = transform.forward;
            if (kb != null)
            {
                float mx = (kb.dKey.isPressed ? 1f : 0f) - (kb.aKey.isPressed ? 1f : 0f);
                float mz = (kb.wKey.isPressed ? 1f : 0f) - (kb.sKey.isPressed ? 1f : 0f);
                Vector3 inputDir = transform.right * mx + transform.forward * mz;
                if (inputDir.sqrMagnitude > 0.01f)
                {
                    dir = inputDir.normalized;
                }
            }

            isDashBursting = true;
            dashBurstDir = dir;
            dashBurstRemaining = Mathf.Max(0.1f, burstDuration);
            dashBurstSpeed = burstDistance / dashBurstRemaining;

            dashSpeedMultiplier = postSpeedMultiplier;
            dashBoostEndTime = Time.time + burstDuration + postBoostDuration;
        }

        /// <summary>Sprint 4: Đẩy người chơi lùi một đoạn (vd. đòn vồ của Trùm: 2m).</summary>
        public void ApplyKnockback(Vector3 worldDirection, float distance, float duration = 0.25f)
        {
            worldDirection.y = 0f;
            if (worldDirection.sqrMagnitude < 0.0001f || distance <= 0f) return;
            float d = Mathf.Max(0.05f, duration);
            knockbackVelocity = worldDirection.normalized * (distance / d);
            knockbackRemaining = d;
            isDashBursting = false;
            IsSprinting = false;
        }

        /// <summary>Sprint 4: Làm người chơi ngã, không di chuyển được trong một khoảng thời gian (vd. cú húc của Trùm: 1.5s).</summary>
        public void ApplyKnockdown(float duration)
        {
            if (duration <= 0f) return;
            knockdownEndTime = Mathf.Max(knockdownEndTime, Time.time + duration);
            isDashBursting = false;
            IsSprinting = false;
        }

        private void UpdateKnockback()
        {
            if (controller == null || !controller.enabled) return;

            Vector3 move = Vector3.zero;
            if (knockbackRemaining > 0f)
            {
                float step = Mathf.Min(Time.deltaTime, knockbackRemaining);
                knockbackRemaining -= Time.deltaTime;
                move += knockbackVelocity * step;
            }

            float scaleFactor = Mathf.Max(1f, transform.localScale.y);
            if (controller.isGrounded && velocity.y < 0f) velocity.y = -2f * scaleFactor;
            velocity.y += (gravity * scaleFactor) * Time.deltaTime;
            move += velocity * Time.deltaTime;
            controller.Move(move);
        }

        public void SetDraggingHeavyProp(bool dragging)
        {
            isDraggingHeavyProp = dragging;
            if (dragging)
            {
                IsSprinting = false;
            }
        }

        public void SetHealingLock(bool healing)
        {
            isHealingLock = healing;
            if (healing)
            {
                IsSprinting = false;
            }
        }

        public void SetAbsorbingLock(bool absorbing)
        {
            isAbsorbingLock = absorbing;
        }

        public void SetMouseSensitivity(float newSensitivity)
        {
            mouseSensitivity = Mathf.Clamp(newSensitivity, 0.03f, 0.6f);
        }

        public void SetInvertY(bool invert)
        {
            invertMouseY = invert;
        }

        public void ResetStaminaFull()
        {
            currentStamina = maxStamina;
            isStaminaExhausted = false;
            GameEvents.RaisePlayerStaminaChanged(currentStamina, maxStamina);
            if (AudioManager.HasInstance) AudioManager.Instance.SetPlayerExhausted(false);
        }

        public void ResetForCheckpoint()
        {
            velocity = Vector3.zero;
            verticalRotation = 0f;
            isDashBursting = false;
            dashBurstRemaining = 0f;
            dashSpeedMultiplier = 1f;
            dashBoostEndTime = 0f;
            knockbackRemaining = 0f;
            knockbackVelocity = Vector3.zero;
            knockdownEndTime = 0f;
            isDraggingHeavyProp = false;
            isHealingLock = false;
            isAbsorbingLock = false;
            isElevatorLocked = false;
            IsCrouching = false;
            IsSprinting = false;
            shakeTimer = 0f;

            if (cameraRoot != null)
            {
                cameraRoot.localRotation = Quaternion.identity;
            }

            SetHiddenState(false, false);
            ResetStaminaFull();
            ResetFallSafetyToCurrentPosition();
        }

        // Khóa hoặc mở khóa di chuyển trong thang máy.
        public void SetElevatorLock(bool locked)
        {
            isElevatorLocked = locked;

            if (locked)
            {
                velocity = Vector3.zero;
                IsSprinting = false;
                isDashBursting = false;
                dashBurstRemaining = 0f;
            }
        }

        // Dịch chuyển người chơi đến cabin của tầng đích.
        public void TeleportToElevator(Transform arrivalPoint, bool preserveLookRotation = false)
        {
            if (arrivalPoint == null || controller == null) return;

            bool wasEnabled = controller.enabled;
            controller.enabled = false;

            // Tính độ cao bù dựa trên Character Controller.
            float heightOffset = Mathf.Max(0f, controller.height * 0.5f - controller.center.y) * transform.lossyScale.y;
            Vector3 targetPosition = arrivalPoint.position + Vector3.up * (heightOffset + 0.05f);

            Quaternion targetRotation = preserveLookRotation ? transform.rotation : arrivalPoint.rotation;
            transform.SetPositionAndRotation(targetPosition, targetRotation);

            velocity = Vector3.zero;
            wasGroundedLastFrame = true;
            controller.enabled = wasEnabled;
            ResetFallSafetyToCurrentPosition();
        }

        private void ResetFallSafetyToCurrentPosition()
        {
            lastSafeGroundedPos = transform.position;
            prevSafeGroundedPos = transform.position;
            hasPrevSafePos = false;
            continuousFallTime = 0f;
            fallStartY = transform.position.y;
            nextSafeSampleTime = Time.time + SafeSampleInterval;
        }

        private void UpdateFallSafetyNet()
        {
            if (controller == null || !controller.enabled || isHidden || isElevatorLocked)
            {
                continuousFallTime = 0f;
                fallStartY = transform.position.y;
                return;
            }

            if (controller.isGrounded)
            {
                continuousFallTime = 0f;
                fallStartY = transform.position.y;

                if (Time.time >= nextSafeSampleTime && HasSolidWalkableGroundBelow(1.3f, out _))
                {
                    nextSafeSampleTime = Time.time + SafeSampleInterval;
                    Vector3 cur = transform.position;
                    if ((cur - lastSafeGroundedPos).sqrMagnitude >= SafeSampleMinMoveSqr)
                    {
                        prevSafeGroundedPos = lastSafeGroundedPos;
                        hasPrevSafePos = true;
                        lastSafeGroundedPos = cur;
                    }
                }
                return;
            }

            // Đang lơ lửng / rơi xuống
            if (velocity.y < -0.5f)
            {
                if (continuousFallTime <= 0f)
                {
                    fallStartY = transform.position.y;
                }
                continuousFallTime += Time.deltaTime;
            }

            float dropDistance = fallStartY - transform.position.y;
            bool fellIntoVoid = dropDistance >= VoidFallMinDropNoGround && !HasAnyFloorBelow(18f);
            bool fellTooLong = continuousFallTime >= VoidFallMaxDuration && dropDistance >= VoidFallFallbackDrop;

            if ((fellIntoVoid || fellTooLong) && Time.time - lastVoidRecoveryTime > 1.0f)
            {
                RecoverFromVoidFall();
            }
        }

        private bool HasSolidWalkableGroundBelow(float maxDist, out Vector3 hitPoint)
        {
            hitPoint = transform.position;
            Vector3 origin = transform.position + Vector3.up * 0.45f;
            int hitCount = Physics.RaycastNonAlloc(origin, Vector3.down, fallSafetyHits, maxDist, ~0, QueryTriggerInteraction.Ignore);
            float nearest = float.MaxValue;
            bool found = false;

            for (int i = 0; i < hitCount; i++)
            {
                RaycastHit h = fallSafetyHits[i];
                if (h.collider == null || h.transform == transform || h.transform.IsChildOf(transform)) continue;
                if (h.normal.y < 0.7f) continue;
                if (h.distance < nearest)
                {
                    nearest = h.distance;
                    hitPoint = h.point;
                    found = true;
                }
            }
            return found;
        }

        private bool HasAnyFloorBelow(float maxDist)
        {
            Vector3 origin = transform.position + Vector3.up * 0.35f;
            int hitCount = Physics.RaycastNonAlloc(origin, Vector3.down, fallSafetyHits, maxDist, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < hitCount; i++)
            {
                RaycastHit h = fallSafetyHits[i];
                if (h.collider == null || h.transform == transform || h.transform.IsChildOf(transform)) continue;
                if (h.normal.y >= 0.5f) return true;
            }
            return false;
        }

        private void RecoverFromVoidFall()
        {
            lastVoidRecoveryTime = Time.time;
            Vector3 safePos = hasPrevSafePos ? prevSafeGroundedPos : lastSafeGroundedPos;
            Vector3 targetPos = safePos + Vector3.up * 0.15f;

            bool wasEnabled = controller.enabled;
            controller.enabled = false;
            transform.position = targetPos;
            velocity = Vector3.zero;
            isDashBursting = false;
            dashBurstRemaining = 0f;
            knockbackRemaining = 0f;
            knockbackVelocity = Vector3.zero;
            continuousFallTime = 0f;
            fallStartY = targetPos.y;
            wasGroundedLastFrame = true;
            controller.enabled = wasEnabled;

            // Đưa điểm an toàn hiện tại về đúng vị trí vừa kéo lên
            lastSafeGroundedPos = safePos;
            hasPrevSafePos = false;

            if (GameHUDManager.HasInstance)
            {
                GameHUDManager.Instance.TriggerBriefBlackFade(0.45f);
                GameHUDManager.Instance.ShowNotification("Đã tự động đưa bạn trở lại vị trí an toàn.", 2.0f);
            }
        }

        public void SetHiddenState(bool hidden, bool lockMovement)
        {
            isHidden = hidden;
            isMovementLocked = lockMovement;
            if (controller != null)
            {
                controller.enabled = !lockMovement;
            }
            GameEvents.RaisePlayerHiddenChanged(hidden);
        }
    }
}
