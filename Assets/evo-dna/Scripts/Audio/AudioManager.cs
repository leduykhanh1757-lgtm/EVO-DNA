using UnityEngine;
using EvoDNA.AI;
using EvoDNA.Systems;

namespace EvoDNA.Audio
{
    /// <summary>
    /// Hệ thống quản lý Âm thanh tập trung cho Evo-DNA (Zero-GC):
    /// - Tự động tải AudioLibrary từ Resources/EvoDNA_AudioLibrary (không cần sửa SampleScene).
    /// - Tự chuyển mượt nhạc nền (Main Menu / Lab Dark Ambient / Rượt đuổi Chase / Safe Room / Boss).
    /// - Tự phát nhịp tim khi HP <= 30, thở gấp khi kiệt sức, tiếng kéo vật nặng, gồng DNA, đèn UV, còi báo động.
    /// - Pool 16 AudioSource 3D phát âm thanh không gian có suy hao theo khoảng cách.
    /// </summary>
    public class AudioManager : MonoBehaviour
    {
        private const string LibraryResourcePath = "EvoDNA_AudioLibrary";
        private const int Pool3DSize = 16;

        private static AudioManager instance;

        public static bool HasInstance => instance != null;

        public static AudioManager Instance
        {
            get
            {
                if (instance == null)
                {
                    instance = FindFirstObjectByType<AudioManager>();
                    if (instance == null)
                    {
                        GameObject go = new GameObject("EvoDNA_AudioManager");
                        instance = go.AddComponent<AudioManager>();
                    }
                }
                return instance;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            instance = null;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void BootstrapAfterSceneLoad()
        {
            _ = Instance;
        }

        [Header("Audio Library (Tự tải từ Resources/EvoDNA_AudioLibrary)")]
        [SerializeField] private AudioLibrary library;

        // Dual BGM Crossfade channels
        private AudioSource bgmSourceA;
        private AudioSource bgmSourceB;
        private bool usingChannelA = true;
        private AudioClip currentTargetBgm;
        private float currentTargetBgmVolume = 0.32f;
        private float chaseHoldTimer;
        private bool isSafeRoomActive;
        private bool isBossFightActive;
        private float bossTensionVolume;
        private bool isCutsceneAudioMuted;

        // 2D SFX & Continuous Loop channels
        private AudioSource sfx2DSource;
        private AudioSource heartbeatSource;
        private AudioSource pantingSource;
        private AudioSource dragLoopSource;
        private AudioSource dnaChargeSource;
        private AudioSource uvHumSource;
        private AudioSource alarm3DSource;
        private AudioSource generator3DSource;
        // Âm lượng tiếng máy phát điện (trước đây 0.45 - quá to khi đứng trong Phòng máy phát)
        private const float GeneratorLoopVolume = 0.2f;
        private AudioSource elevatorMoveSource;
        private float alarmRemainingTimer;

        // 3D Spatial SFX Pool
        private readonly AudioSource[] pool3D = new AudioSource[Pool3DSize];
        private int pool3DCursor;

        // Runtime player feedback states
        private float cachedHpRatio = 1f;
        private bool isPlayerExhausted;
        private float lastUiHoverTime = -99f;

        public AudioLibrary Library => library;

        private void Awake()
        {
            if (instance != null && instance != this)
            {
                Destroy(gameObject);
                return;
            }

            instance = this;
            EnsureLibraryLoaded();
            PrewarmAudioLibrary();
            BuildAudioSources();
        }

        private void OnEnable()
        {
            GameEvents.OnPlayerHealthChanged += HandlePlayerHealthChanged;
            GameEvents.OnPlayerDamaged += HandlePlayerDamaged;
            GameEvents.OnPlayerDied += HandlePlayerDied;
            GameEvents.OnPlayerRespawned += HandlePlayerRespawned;
        }

        private void OnDisable()
        {
            GameEvents.OnPlayerHealthChanged -= HandlePlayerHealthChanged;
            GameEvents.OnPlayerDamaged -= HandlePlayerDamaged;
            GameEvents.OnPlayerDied -= HandlePlayerDied;
            GameEvents.OnPlayerRespawned -= HandlePlayerRespawned;
        }

        private void EnsureLibraryLoaded()
        {
            if (library != null) return;
            library = Resources.Load<AudioLibrary>(LibraryResourcePath);

#if UNITY_EDITOR
            if (library == null)
            {
                library = UnityEditor.AssetDatabase.LoadAssetAtPath<AudioLibrary>("Assets/evo-dna/Resources/EvoDNA_AudioLibrary.asset");
            }
#endif
        }

        private void PrewarmAudioLibrary()
        {
            if (library == null) return;

            // Tải trước toàn bộ clip quan trọng trên luồng nền (loadInBackground = true) ngay khi khởi tạo
            // để tuyệt đối không xảy ra hiện tượng khựng/đơ main thread khi quái phát hiện hoặc đổi nhạc đột ngột.
            WarmClip(library.bgmMainMenu);
            WarmClip(library.ambLabDarkHum);
            WarmClip(library.bgmChaseTense);
            WarmClip(library.bgmSafeRoomCalm);
            WarmClip(library.bgmBossSubjectZero);

            WarmClipArray(library.footstepsConcrete);
            WarmClip(library.footstepMetal);
            WarmClip(library.footstepWater);
            WarmClip(library.footstepBrokenGlass);
            WarmClip(library.jumpLand);
            WarmClip(library.heartbeatLoop);
            WarmClip(library.panting);
            WarmClip(library.cough);
            WarmClip(library.earRing);
            WarmClipArray(library.playerHurt);
            WarmClip(library.medkitUse);
            WarmClip(library.playerDeathSting);

            WarmClip(library.knifeSwing);
            WarmClip(library.knifeHitFlesh);
            WarmClip(library.knifeBreak);
            WarmClip(library.pistolFire);
            WarmClip(library.pistolDryFire);
            WarmClip(library.pistolReload);

            WarmClip(library.flashlightClick);
            WarmClip(library.flashlightDepleted);
            WarmClip(library.flashlightUvHum);

            WarmClip(library.dnaAbsorbCharge);
            WarmClip(library.dnaDash);
            WarmClip(library.dnaCloak);

            WarmClip(library.doorMetalOpen);
            WarmClip(library.doorMetalClose);
            WarmClip(library.doorLabSlide);
            WarmClip(library.doorLockedRattle);
            WarmClip(library.keypadBeep);
            WarmClip(library.keypadGranted);
            WarmClip(library.keypadDenied);
            WarmClip(library.keypadAlarmLoop);
            WarmClip(library.fusePlace);
            WarmClip(library.itemPickup);
            WarmClip(library.docPageTurn);
            WarmClip(library.lockerOpenClose);
            WarmClip(library.propDragLoop);
            WarmClip(library.propMetalDrop);
            WarmClip(library.chemicalBreak);
            WarmClip(library.generatorLoop);
            WarmClip(library.elevatorMove);
            WarmClip(library.elevatorBell);
            WarmClip(library.intercomChime);
            WarmClip(library.trapElectricArc);
            WarmClip(library.trapGasHiss);

            WarmClip(library.crawlerIdleLoop);
            WarmClip(library.crawlerAlert);
            WarmClip(library.crawlerAttack);
            WarmClip(library.crawlerDeath);
            WarmClip(library.infiltratorWhisper);
            WarmClip(library.bossRoar);
            WarmClip(library.bossAcidSpit);

            WarmClip(library.uiClick);
            WarmClip(library.uiHover);
            WarmClip(library.uiBagOpen);
            WarmClip(library.uiObjective);
            WarmClip(library.uiSaveGame);
        }

        private static void WarmClip(AudioClip clip)
        {
            if (clip != null && clip.loadState == AudioDataLoadState.Unloaded)
            {
                clip.LoadAudioData();
            }
        }

        private static void WarmClipArray(AudioClip[] clips)
        {
            if (clips == null) return;
            for (int i = 0; i < clips.Length; i++)
            {
                WarmClip(clips[i]);
            }
        }

        private void BuildAudioSources()
        {
            bgmSourceA = CreateChildSource("BGM_ChannelA", loop: true, spatial: false);
            bgmSourceB = CreateChildSource("BGM_ChannelB", loop: true, spatial: false);
            bgmSourceA.volume = 0f;
            bgmSourceB.volume = 0f;

            sfx2DSource = CreateChildSource("SFX_2D", loop: false, spatial: false);
            heartbeatSource = CreateChildSource("Loop_Heartbeat", loop: true, spatial: false);
            pantingSource = CreateChildSource("Loop_Panting", loop: true, spatial: false);
            dnaChargeSource = CreateChildSource("Loop_DNACharge", loop: true, spatial: false);
            uvHumSource = CreateChildSource("Loop_UVHum", loop: true, spatial: false);

            dragLoopSource = CreateChildSource("Loop_HeavyDrag3D", loop: true, spatial: true, minDist: 1.5f, maxDist: 16f);
            alarm3DSource = CreateChildSource("Loop_KeypadAlarm3D", loop: true, spatial: true, minDist: 2.5f, maxDist: 24f);
            generator3DSource = CreateChildSource("Loop_Generator3D", loop: true, spatial: true, minDist: 2.0f, maxDist: 18f);
            elevatorMoveSource = CreateChildSource("Loop_ElevatorMove", loop: true, spatial: false);

            GameObject poolRoot = new GameObject("SFX_3D_Pool");
            poolRoot.transform.SetParent(transform, false);
            for (int i = 0; i < Pool3DSize; i++)
            {
                GameObject sObj = new GameObject($"SFX3D_{i}");
                sObj.transform.SetParent(poolRoot.transform, false);
                AudioSource src = sObj.AddComponent<AudioSource>();
                src.playOnAwake = false;
                src.loop = false;
                src.spatialBlend = 1f;
                src.rolloffMode = AudioRolloffMode.Logarithmic;
                src.minDistance = 1.5f;
                src.maxDistance = 24f;
                src.dopplerLevel = 0f;
                pool3D[i] = src;
            }
        }

        private AudioSource CreateChildSource(string objName, bool loop, bool spatial, float minDist = 1.5f, float maxDist = 20f)
        {
            GameObject go = new GameObject(objName);
            go.transform.SetParent(transform, false);
            AudioSource src = go.AddComponent<AudioSource>();
            src.playOnAwake = false;
            src.loop = loop;
            src.spatialBlend = spatial ? 1f : 0f;
            src.rolloffMode = AudioRolloffMode.Logarithmic;
            src.minDistance = minDist;
            src.maxDistance = maxDist;
            src.dopplerLevel = 0f;
            return src;
        }

        private void Update()
        {
            if (library == null) return;

            float dt = Time.unscaledDeltaTime;
            UpdateDynamicMusic(dt);
            UpdateSurvivalLoops(dt);
            UpdateAlarmTimer(dt);
        }

        // =====================================================================
        // NHẠC NỀN ĐỘNG (MAIN MENU / LAB AMBIENT / CHASE / SAFE ROOM / BOSS)
        // =====================================================================

        public void SetSafeRoomMusic(bool inSafeRoom)
        {
            isSafeRoomActive = inSafeRoom;
        }

        public void SetBossMusic(bool inBossFight)
        {
            isBossFightActive = inBossFight;
        }

        /// <summary>
        /// Nhạc căng thẳng nhỏ trong lúc Trùm đã thức nhưng chưa gặp người chơi (0 = tắt).
        /// Tự nhường cho nhạc rượt đuổi và nhạc đánh Trùm.
        /// </summary>
        public void SetBossTension(float volume)
        {
            bossTensionVolume = Mathf.Clamp01(volume);
        }

        public void SetCutsceneAudioMuted(bool muted)
        {
            isCutsceneAudioMuted = muted;
        }

        private void UpdateDynamicMusic(float dt)
        {
            GameFlowState state = GameFlowManager.CurrentState;
            AudioClip desiredClip = null;
            float desiredVol = 0.30f;
            bool isTensionOnly = false;

            if (isCutsceneAudioMuted)
            {
                desiredClip = null;
                desiredVol = 0f;
                chaseHoldTimer = 0f;
            }
            else if (state == GameFlowState.MainMenu || (state == GameFlowState.Settings && !GameFlowManager.HasStartedSession))
            {
                desiredClip = library.bgmMainMenu != null ? library.bgmMainMenu : library.ambLabDarkHum;
                desiredVol = 0.36f;
                chaseHoldTimer = 0f;
            }
            else if (state == GameFlowState.GameOver)
            {
                desiredClip = null;
                desiredVol = 0f;
                chaseHoldTimer = 0f;
            }
            else
            {
                int alert = MonsterAI.GetHighestAlertLevel();
                if (alert >= 2)
                {
                    chaseHoldTimer = 3.5f;
                }
                else if (chaseHoldTimer > 0f && state == GameFlowState.Playing)
                {
                    chaseHoldTimer -= Time.deltaTime;
                }

                if (isBossFightActive && library.bgmBossSubjectZero != null)
                {
                    desiredClip = library.bgmBossSubjectZero;
                    desiredVol = 0.45f;
                }
                else if (chaseHoldTimer > 0f && library.bgmChaseTense != null)
                {
                    desiredClip = library.bgmChaseTense;
                    desiredVol = 0.42f;
                }
                else if (bossTensionVolume > 0f && library.bgmChaseTense != null)
                {
                    desiredClip = library.bgmChaseTense;
                    desiredVol = bossTensionVolume;
                    isTensionOnly = true;
                }
                else if (isSafeRoomActive && library.bgmSafeRoomCalm != null)
                {
                    desiredClip = library.bgmSafeRoomCalm;
                    desiredVol = 0.30f;
                }
                else
                {
                    desiredClip = library.ambLabDarkHum;
                    desiredVol = 0.28f;
                }

                // Giảm nhẹ âm lượng nhạc khi đang Pause / Settings
                if (state == GameFlowState.Paused || state == GameFlowState.Settings)
                {
                    desiredVol *= 0.42f;
                }
            }

            if (desiredClip != currentTargetBgm)
            {
                currentTargetBgm = desiredClip;
                AudioSource currentFading = usingChannelA ? bgmSourceB : bgmSourceA;

                // Nếu bản nhạc cần phát vẫn đang fade-out dở ở kênh kia thì đảo kênh kéo âm lượng lên lại ngay
                // (không Stop/Play lại từ đầu và không tạo khựng âm thanh).
                if (desiredClip != null && currentFading != null && currentFading.clip == desiredClip && currentFading.isPlaying)
                {
                    usingChannelA = !usingChannelA;
                }
                else
                {
                    usingChannelA = !usingChannelA;
                    AudioSource incoming = usingChannelA ? bgmSourceA : bgmSourceB;
                    if (incoming != null)
                    {
                        incoming.Stop();
                        incoming.clip = desiredClip;
                        incoming.volume = 0f;
                        if (desiredClip != null)
                        {
                            if (desiredClip.loadState == AudioDataLoadState.Unloaded)
                            {
                                desiredClip.LoadAudioData();
                            }
                            if (desiredClip.loadState == AudioDataLoadState.Loaded)
                            {
                                incoming.Play();
                            }
                        }
                    }
                }
            }

            currentTargetBgmVolume = desiredVol * GameFlowManager.CurrentMusicVolume;

            AudioSource activeSrc = usingChannelA ? bgmSourceA : bgmSourceB;
            AudioSource fadingSrc = usingChannelA ? bgmSourceB : bgmSourceA;
            float fadeRate = (desiredClip == library.bgmChaseTense) ? 0.65f : 0.35f;
            if (isTensionOnly) fadeRate = 0.06f; // len lỏi vào / hạ xuống thật chậm

            if (activeSrc != null)
            {
                if (activeSrc.clip != null && !activeSrc.isPlaying)
                {
                    if (activeSrc.clip.loadState == AudioDataLoadState.Unloaded)
                    {
                        activeSrc.clip.LoadAudioData();
                    }
                    if (activeSrc.clip.loadState == AudioDataLoadState.Loaded)
                    {
                        activeSrc.Play();
                    }
                }
                if (activeSrc.isPlaying)
                {
                    activeSrc.volume = Mathf.MoveTowards(activeSrc.volume, currentTargetBgmVolume, dt * fadeRate);
                }
            }

            if (fadingSrc != null && fadingSrc.isPlaying)
            {
                float fadeOutSpeed = isCutsceneAudioMuted ? 1.8f : 0.45f;
                fadingSrc.volume = Mathf.MoveTowards(fadingSrc.volume, 0f, dt * fadeOutSpeed);
                if (fadingSrc.volume <= 0.002f)
                {
                    fadingSrc.Stop();
                }
            }
        }

        private void UpdateSurvivalLoops(float dt)
        {
            bool playing = !GameFlowManager.IsGameplayBlocked;
            float sfxMul = GameFlowManager.CurrentSfxVolume;

            // 1. Nhịp tim đập dồn khi máu <= 30%
            bool wantHeartbeat = playing && cachedHpRatio > 0f && cachedHpRatio <= 0.30f && library.heartbeatLoop != null;
            if (heartbeatSource != null)
            {
                if (wantHeartbeat)
                {
                    if (heartbeatSource.clip != library.heartbeatLoop) heartbeatSource.clip = library.heartbeatLoop;
                    if (!heartbeatSource.isPlaying) heartbeatSource.Play();
                    float severity = 1f - Mathf.Clamp01(cachedHpRatio / 0.30f);
                    heartbeatSource.pitch = Mathf.Lerp(0.95f, 1.24f, severity);
                    heartbeatSource.volume = Mathf.MoveTowards(heartbeatSource.volume, Mathf.Lerp(0.28f, 0.58f, severity) * sfxMul, dt * 0.8f);
                }
                else if (heartbeatSource.isPlaying)
                {
                    heartbeatSource.volume = Mathf.MoveTowards(heartbeatSource.volume, 0f, dt * 1.2f);
                    if (heartbeatSource.volume <= 0.005f) heartbeatSource.Stop();
                }
            }

            // 2. Thở gấp khi hụt hơi Stamina hoặc máu quá yếu (<= 22%)
            bool wantPanting = playing && (isPlayerExhausted || (cachedHpRatio > 0f && cachedHpRatio <= 0.22f)) && library.panting != null;
            if (pantingSource != null)
            {
                if (wantPanting)
                {
                    if (pantingSource.clip != library.panting) pantingSource.clip = library.panting;
                    if (!pantingSource.isPlaying) pantingSource.Play();
                    pantingSource.volume = Mathf.MoveTowards(pantingSource.volume, 0.34f * sfxMul, dt * 0.9f);
                }
                else if (pantingSource.isPlaying)
                {
                    pantingSource.volume = Mathf.MoveTowards(pantingSource.volume, 0f, dt * 1.1f);
                    if (pantingSource.volume <= 0.005f) pantingSource.Stop();
                }
            }

            // Dừng các loop tương tác nếu đang Pause/Menu
            if (!playing)
            {
                if (dragLoopSource != null && dragLoopSource.isPlaying) dragLoopSource.Pause();
                if (dnaChargeSource != null && dnaChargeSource.isPlaying) dnaChargeSource.Pause();
                if (uvHumSource != null && uvHumSource.isPlaying) uvHumSource.Pause();
                if (generator3DSource != null && generator3DSource.isPlaying) generator3DSource.Pause();
                if (elevatorMoveSource != null && elevatorMoveSource.isPlaying) elevatorMoveSource.Pause();
            }
            else
            {
                if (uvHumSource != null && uvHumSource.clip != null && uvHumSource.volume > 0.01f && !uvHumSource.isPlaying)
                {
                    uvHumSource.UnPause();
                }
                if (generator3DSource != null && generator3DSource.clip != null && generator3DSource.volume > 0.01f)
                {
                    generator3DSource.volume = GeneratorLoopVolume * sfxMul;
                    if (!generator3DSource.isPlaying) generator3DSource.UnPause();
                }
                if (elevatorMoveSource != null && elevatorMoveSource.clip != null && elevatorMoveSource.volume > 0.01f)
                {
                    elevatorMoveSource.volume = 0.55f * sfxMul;
                    if (!elevatorMoveSource.isPlaying) elevatorMoveSource.UnPause();
                }
            }
        }

        private void UpdateAlarmTimer(float dt)
        {
            if (alarmRemainingTimer > 0f)
            {
                if (!GameFlowManager.IsGameplayBlocked)
                {
                    alarmRemainingTimer -= Time.deltaTime;
                }
                if (alarmRemainingTimer <= 0f && alarm3DSource != null && alarm3DSource.isPlaying)
                {
                    alarm3DSource.Stop();
                }
            }
        }

        // =====================================================================
        // SỰ KIỆN TỰ ĐỘNG TỪ GAMEEVENTS
        // =====================================================================

        private void HandlePlayerHealthChanged(float currentHp, float maxHp)
        {
            cachedHpRatio = maxHp > 0.01f ? Mathf.Clamp01(currentHp / maxHp) : 0f;
        }

        private void HandlePlayerDamaged(float damage)
        {
            if (library == null) return;

            if (library.playerHurt != null && library.playerHurt.Length > 0)
            {
                AudioClip hurtClip = library.playerHurt[Random.Range(0, library.playerHurt.Length)];
                Play2D(hurtClip, 0.72f, 0.94f, 1.06f);
            }

            if (damage >= 28f && library.earRing != null)
            {
                Play2D(library.earRing, 0.28f, 1f, 1f);
            }
        }

        private void HandlePlayerDied()
        {
            SetHeavyDragLoop(false, Vector3.zero);
            SetDnaChargeLoop(false);
            SetUvHumActive(false);
            if (library != null && library.playerDeathSting != null)
            {
                Play2D(library.playerDeathSting, 0.78f, 1f, 1f);
            }
        }

        private void HandlePlayerRespawned()
        {
            cachedHpRatio = 1f;
            isPlayerExhausted = false;
            chaseHoldTimer = 0f;
            alarmRemainingTimer = 0f;
            if (alarm3DSource != null && alarm3DSource.isPlaying) alarm3DSource.Stop();
            SetHeavyDragLoop(false, Vector3.zero);
            SetDnaChargeLoop(false);
            SetUvHumActive(false);
            SetElevatorMoveLoop(false);
        }

        // =====================================================================
        // HÀM PHÁT ÂM THANH 2D / 3D CỐT LÕI (ZERO-GC)
        // =====================================================================

        public void Play2D(AudioClip clip, float volume = 0.8f, float pitchMin = 1f, float pitchMax = 1f)
        {
            if (clip == null || sfx2DSource == null) return;
            if (clip.loadState == AudioDataLoadState.Unloaded)
            {
                clip.LoadAudioData();
            }
            if (clip.loadState != AudioDataLoadState.Loaded) return;
            sfx2DSource.pitch = (Mathf.Approximately(pitchMin, pitchMax)) ? pitchMin : Random.Range(pitchMin, pitchMax);
            sfx2DSource.PlayOneShot(clip, Mathf.Clamp01(volume * GameFlowManager.CurrentSfxVolume));
        }

        public void Play3D(AudioClip clip, Vector3 position, float volume = 0.85f, float minDist = 1.5f, float maxDist = 24f, float pitchMin = 0.95f, float pitchMax = 1.05f)
        {
            if (clip == null) return;
            if (clip.loadState == AudioDataLoadState.Unloaded)
            {
                clip.LoadAudioData();
            }
            if (clip.loadState != AudioDataLoadState.Loaded) return;

            AudioSource chosen = null;
            for (int i = 0; i < Pool3DSize; i++)
            {
                int idx = (pool3DCursor + i) % Pool3DSize;
                if (pool3D[idx] != null && !pool3D[idx].isPlaying)
                {
                    chosen = pool3D[idx];
                    pool3DCursor = (idx + 1) % Pool3DSize;
                    break;
                }
            }

            if (chosen == null)
            {
                chosen = pool3D[pool3DCursor];
                pool3DCursor = (pool3DCursor + 1) % Pool3DSize;
            }

            if (chosen == null) return;

            chosen.transform.position = position;
            chosen.minDistance = minDist;
            chosen.maxDistance = maxDist;
            chosen.pitch = Mathf.Approximately(pitchMin, pitchMax) ? pitchMin : Random.Range(pitchMin, pitchMax);
            chosen.volume = Mathf.Clamp01(volume * GameFlowManager.CurrentSfxVolume);
            chosen.clip = clip;
            chosen.Play();
        }

        // =====================================================================
        // CÁC HÀM TIỆN ÍCH GẮN VÀO TỪNG HÀNH ĐỘNG TRONG GAME
        // =====================================================================

        public void SetPlayerExhausted(bool exhausted)
        {
            isPlayerExhausted = exhausted;
        }

        public void PlayFootstep(bool isSprinting, bool isCrouching)
        {
            if (library == null || library.footstepsConcrete == null || library.footstepsConcrete.Length == 0) return;
            AudioClip clip = library.footstepsConcrete[Random.Range(0, library.footstepsConcrete.Length)];
            float vol = isSprinting ? 0.52f : (isCrouching ? 0.16f : 0.34f);
            float pMin = isSprinting ? 1.02f : (isCrouching ? 0.85f : 0.92f);
            float pMax = isSprinting ? 1.14f : (isCrouching ? 0.95f : 1.06f);
            Play2D(clip, vol, pMin, pMax);
        }

        public void PlayJumpLand()
        {
            if (library != null) Play2D(library.jumpLand, 0.55f, 0.94f, 1.04f);
        }

        public void PlayMedkitUse()
        {
            if (library != null) Play2D(library.medkitUse, 0.65f, 0.98f, 1.03f);
        }

        public void PlayKnifeSwing()
        {
            if (library != null) Play2D(library.knifeSwing, 0.68f, 0.94f, 1.08f);
        }

        public void PlayKnifeHitFlesh(Vector3 pos)
        {
            if (library != null) Play3D(library.knifeHitFlesh, pos, 0.82f, 1.5f, 14f, 0.95f, 1.08f);
        }

        public void PlayKnifeBreak()
        {
            if (library != null) Play2D(library.knifeBreak, 0.82f, 0.96f, 1.04f);
        }

        public void PlayPistolFire(Vector3 pos)
        {
            if (library != null) Play3D(library.pistolFire, pos, 0.92f, 3.0f, 36f, 0.96f, 1.04f);
        }

        public void PlayPistolDryFire()
        {
            if (library != null) Play2D(library.pistolDryFire, 0.65f, 0.98f, 1.03f);
        }

        public void PlayPistolReload()
        {
            if (library != null) Play2D(library.pistolReload, 0.72f, 0.98f, 1.02f);
        }

        public void PlayFlashlightClick()
        {
            if (library != null) Play2D(library.flashlightClick, 0.65f, 0.97f, 1.03f);
        }

        public void PlayFlashlightDepleted()
        {
            if (library != null) Play2D(library.flashlightDepleted, 0.70f, 1f, 1f);
        }

        public void SetUvHumActive(bool active)
        {
            if (uvHumSource == null || library == null || library.flashlightUvHum == null) return;
            if (active && !GameFlowManager.IsGameplayBlocked)
            {
                if (uvHumSource.clip != library.flashlightUvHum) uvHumSource.clip = library.flashlightUvHum;
                uvHumSource.volume = 0.14f * GameFlowManager.CurrentSfxVolume;
                if (!uvHumSource.isPlaying) uvHumSource.Play();
            }
            else if (uvHumSource.isPlaying)
            {
                uvHumSource.volume = 0f;
                uvHumSource.Stop();
            }
        }

        public void SetDnaChargeLoop(bool active)
        {
            if (dnaChargeSource == null || library == null || library.dnaAbsorbCharge == null) return;
            if (active)
            {
                if (dnaChargeSource.clip != library.dnaAbsorbCharge) dnaChargeSource.clip = library.dnaAbsorbCharge;
                dnaChargeSource.volume = 0.58f * GameFlowManager.CurrentSfxVolume;
                if (!dnaChargeSource.isPlaying) dnaChargeSource.Play();
            }
            else if (dnaChargeSource.isPlaying)
            {
                dnaChargeSource.Stop();
            }
        }

        public void PlayDnaDash()
        {
            if (library != null) Play2D(library.dnaDash, 0.80f, 0.96f, 1.05f);
        }

        public void PlayDnaCloak()
        {
            if (library != null) Play2D(library.dnaCloak, 0.76f, 0.96f, 1.04f);
        }

        public void PlayDoorToggle(Vector3 pos, bool isSliding, bool opening)
        {
            if (library == null) return;
            if (isSliding)
            {
                Play3D(library.doorLabSlide, pos, 0.78f, 1.8f, 20f, opening ? 1.0f : 0.90f, opening ? 1.04f : 0.94f);
            }
            else
            {
                AudioClip clip = opening ? library.doorMetalOpen : library.doorMetalClose;
                Play3D(clip, pos, 0.78f, 1.5f, 18f, 0.95f, 1.05f);
            }
        }

        public void PlayDoorLocked(Vector3 pos)
        {
            if (library != null) Play3D(library.doorLockedRattle, pos, 0.72f, 1.2f, 12f, 0.96f, 1.04f);
        }

        public void PlayKeypadBeep()
        {
            if (library != null) Play2D(library.keypadBeep, 0.52f, 0.98f, 1.04f);
        }

        public void PlayKeypadGranted()
        {
            if (library != null) Play2D(library.keypadGranted, 0.72f, 1f, 1f);
        }

        public void PlayKeypadDenied()
        {
            if (library != null) Play2D(library.keypadDenied, 0.72f, 1f, 1f);
        }

        public void PlayKeypadAlarm3D(Vector3 pos, float durationSeconds = 10f)
        {
            if (alarm3DSource == null || library == null || library.keypadAlarmLoop == null) return;
            alarm3DSource.transform.position = pos;
            alarm3DSource.clip = library.keypadAlarmLoop;
            alarm3DSource.volume = 0.72f * GameFlowManager.CurrentSfxVolume;
            alarm3DSource.Play();
            alarmRemainingTimer = Mathf.Max(1f, durationSeconds);
        }

        public void PlayFusePlace(Vector3 pos)
        {
            if (library != null) Play3D(library.fusePlace, pos, 0.78f, 1.5f, 18f, 0.98f, 1.04f);
        }

        public void SetGeneratorLoop3D(bool active, Vector3 worldPos)
        {
            if (generator3DSource == null || library == null || library.generatorLoop == null) return;
            if (active)
            {
                generator3DSource.transform.position = worldPos;
                if (generator3DSource.clip != library.generatorLoop) generator3DSource.clip = library.generatorLoop;
                generator3DSource.volume = GeneratorLoopVolume * GameFlowManager.CurrentSfxVolume;
                if (!generator3DSource.isPlaying) generator3DSource.Play();
            }
            else if (generator3DSource.isPlaying)
            {
                generator3DSource.volume = 0f;
                generator3DSource.Stop();
            }
        }

        public void SetElevatorMoveLoop(bool active)
        {
            if (elevatorMoveSource == null || library == null || library.elevatorMove == null) return;
            if (active)
            {
                if (elevatorMoveSource.clip != library.elevatorMove) elevatorMoveSource.clip = library.elevatorMove;
                elevatorMoveSource.volume = 0.55f * GameFlowManager.CurrentSfxVolume;
                if (!elevatorMoveSource.isPlaying) elevatorMoveSource.Play();
            }
            else if (elevatorMoveSource.isPlaying)
            {
                elevatorMoveSource.volume = 0f;
                elevatorMoveSource.Stop();
            }
        }

        public void PlayElevatorBell(Vector3 pos)
        {
            if (library != null) Play3D(library.elevatorBell, pos, 0.85f, 2.0f, 20f, 1f, 1f);
        }

        public void PlayIntercomChime()
        {
            if (library != null) Play2D(library.intercomChime, 0.72f, 1f, 1f);
        }

        public void PlayItemPickup()
        {
            if (library != null) Play2D(library.itemPickup, 0.62f, 0.96f, 1.05f);
        }

        public void PlayDocumentPageTurn()
        {
            if (library != null) Play2D(library.docPageTurn, 0.68f, 0.96f, 1.04f);
        }

        public void PlayLockerOpenClose(Vector3 pos)
        {
            if (library != null) Play3D(library.lockerOpenClose, pos, 0.72f, 1.2f, 14f, 0.95f, 1.05f);
        }

        public void SetHeavyDragLoop(bool active, Vector3 worldPos)
        {
            if (dragLoopSource == null || library == null || library.propDragLoop == null) return;
            if (active)
            {
                dragLoopSource.transform.position = worldPos;
                if (dragLoopSource.clip != library.propDragLoop) dragLoopSource.clip = library.propDragLoop;
                dragLoopSource.volume = 0.55f * GameFlowManager.CurrentSfxVolume;
                if (!dragLoopSource.isPlaying) dragLoopSource.Play();
            }
            else if (dragLoopSource.isPlaying)
            {
                dragLoopSource.Stop();
            }
        }

        public void PlayPropMetalDrop(Vector3 pos)
        {
            if (library != null) Play3D(library.propMetalDrop, pos, 0.75f, 1.5f, 20f, 0.92f, 1.08f);
        }

        public void PlayChemicalBreak(Vector3 pos)
        {
            if (library != null) Play3D(library.chemicalBreak, pos, 0.85f, 2.0f, 22f, 0.95f, 1.05f);
        }

        public void PlayMonsterAlert(Vector3 pos, bool isInfiltrator = false)
        {
            if (library == null) return;
            AudioClip clip = isInfiltrator && library.infiltratorWhisper != null ? library.infiltratorWhisper : library.crawlerAlert;
            Play3D(clip, pos, 0.90f, 2.5f, 30f, 0.94f, 1.06f);
        }

        public void PlayMonsterAttack(Vector3 pos)
        {
            if (library != null) Play3D(library.crawlerAttack, pos, 0.88f, 2.0f, 22f, 0.94f, 1.06f);
        }

        public void PlayMonsterDeath(Vector3 pos)
        {
            if (library != null) Play3D(library.crawlerDeath, pos, 0.88f, 2.0f, 26f, 0.95f, 1.05f);
        }

        public void PlayUiClick()
        {
            if (library != null) Play2D(library.uiClick, 0.55f, 0.98f, 1.03f);
        }

        public void PlayUiHover()
        {
            if (library == null || Time.unscaledTime - lastUiHoverTime < 0.07f) return;
            lastUiHoverTime = Time.unscaledTime;
            Play2D(library.uiHover, 0.25f, 0.98f, 1.04f);
        }

        public void PlayUiBagOpen()
        {
            if (library != null) Play2D(library.uiBagOpen, 0.58f, 0.98f, 1.03f);
        }

        public void PlayUiObjective()
        {
            if (library != null) Play2D(library.uiObjective, 0.58f, 1f, 1f);
        }

        public void PlayUiSaveGame()
        {
            if (library != null) Play2D(library.uiSaveGame, 0.65f, 1f, 1f);
        }
    }
}
