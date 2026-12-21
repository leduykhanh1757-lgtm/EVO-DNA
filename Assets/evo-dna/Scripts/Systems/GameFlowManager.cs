using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using EvoDNA.Audio;
using EvoDNA.Interaction;
using EvoDNA.Player;
using EvoDNA.UI;

namespace EvoDNA.Systems
{
    public enum GameFlowState
    {
        MainMenu = 0,
        Playing = 1,
        Paused = 2,
        GameOver = 3,
        Settings = 4,
        Cutscene = 5
    }

    /// <summary>
    /// Quản lý vòng đời trò chơi theo GDD Hình 5.1:
    /// Main Menu -> Gameplay -> Pause (Esc, Time.timeScale = 0) / Settings -> Game Over (Tải Checkpoint / Về Menu).
    /// </summary>
    public class GameFlowManager : MonoBehaviour
    {
        private const string PrefMasterVolume = "EvoDNA_MasterVolume";
        private const string PrefMouseSens = "EvoDNA_MouseSens";
        private const string PrefInvertY = "EvoDNA_InvertY";
        private const string PrefQuality = "EvoDNA_Quality";
#if UNITY_WEBGL && !UNITY_EDITOR
        private const int DefaultQualityIndex = 0; // Mobile: mức PC quá nặng cho trình duyệt
#else
        private const int DefaultQualityIndex = 1; // PC
#endif
        private const string PrefVSync = "EvoDNA_VSync";
        private const string PrefBrightness = "EvoDNA_Brightness";
        private const string PrefWindowMode = "EvoDNA_WindowMode";
        private const string PrefResolution = "EvoDNA_Resolution";
        private const string PrefShadowQuality = "EvoDNA_ShadowQuality";
        private const string PrefSfxVolume = "EvoDNA_SfxVolume";
        private const string PrefMusicVolume = "EvoDNA_MusicVolume";
        private const string PrefDialogueVolume = "EvoDNA_DialogueVolume";

        private static GameFlowManager instance;
        private static int lastEscConsumedFrame = -1;
        private static bool pendingStartNewGameAfterReload;

        public static void ConsumeEscapeThisFrame()
        {
            lastEscConsumedFrame = Time.frameCount;
        }

        [Header("Startup Mode")]
        [SerializeField] private bool showMainMenuOnStart = true;

        private GameFlowState currentState = GameFlowState.Playing;
        private GameFlowState stateBeforeSettings = GameFlowState.MainMenu;
        private bool hasStartedSession;

        private FirstPersonController playerController;
        private PlayerHealth playerHealth;

        // Cached Settings Values
        public float MasterVolume { get; private set; } = 1.0f;
        public float MouseSensitivity { get; private set; } = 0.15f;
        public bool InvertMouseY { get; private set; }
        public int QualityIndex { get; private set; } = 1;
        public bool VSyncEnabled { get; private set; } = true;
        public float Brightness { get; private set; } = 0.5f;
        public float SfxVolume { get; private set; } = 1f;
        public float MusicVolume { get; private set; } = 1f;
        public float DialogueVolume { get; private set; } = 1f;
        public int WindowModeIndex { get; private set; } = 0;
        public int ResolutionIndex { get; private set; } = 0;
        public int ShadowQualityIndex { get; private set; } = 2;
        private readonly List<AudioSource> cachedAudioSources = new List<AudioSource>();
        private readonly Dictionary<AudioSource, float> audioSourceBaseVolumes = new Dictionary<AudioSource, float>();
        private float audioRefreshTimer;

        public string WindowModeLabel => WindowModeIndex == 0 ? "Fullscreen" : WindowModeIndex == 1 ? "Windowed" : "Borderless";
        public string ResolutionLabel => GetAvailableResolutions().Length > 0 ? GetAvailableResolutions()[Mathf.Clamp(ResolutionIndex, 0, GetAvailableResolutions().Length - 1)].width + " x " + GetAvailableResolutions()[Mathf.Clamp(ResolutionIndex, 0, GetAvailableResolutions().Length - 1)].height : Screen.currentResolution.width + " x " + Screen.currentResolution.height;
        public string QualityLabel => QualityIndex >= 0 && QualityIndex < QualitySettings.names.Length ? QualitySettings.names[QualityIndex] : "Medium";
        public string ShadowQualityLabel => new[] { "Low", "Medium", "High" }[Mathf.Clamp(ShadowQualityIndex, 0, 2)];

        public static GameFlowState CurrentState => instance != null ? instance.currentState : GameFlowState.Playing;
        public static bool IsGameplayBlocked => instance != null && instance.currentState != GameFlowState.Playing;
        public static bool HasStartedSession => instance != null && instance.hasStartedSession;
        public static float CurrentMusicVolume => instance != null ? instance.MusicVolume : 1f;
        public static float CurrentSfxVolume => instance != null ? instance.SfxVolume : 1f;

        public static GameFlowManager Instance
        {
            get
            {
                if (instance == null)
                {
                    instance = FindFirstObjectByType<GameFlowManager>();
                    if (instance == null)
                    {
                        GameObject go = new GameObject("EvoDNA_GameFlowManager");
                        instance = go.AddComponent<GameFlowManager>();
                    }
                }
                return instance;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            instance = null;
            lastEscConsumedFrame = -1;
            pendingStartNewGameAfterReload = false;
            Time.timeScale = 1f;
        }

        private void Awake()
        {
            if (instance != null && instance != this)
            {
                Destroy(gameObject);
                return;
            }
            instance = this;
            LoadSavedSettings();
        }

        private void OnEnable()
        {
            GameEvents.OnPlayerDied += HandlePlayerDied;
        }

        private void OnDisable()
        {
            GameEvents.OnPlayerDied -= HandlePlayerDied;
        }

        private void Start()
        {
            CachePlayer();
            ApplySettingsToRuntime();

            if (pendingStartNewGameAfterReload)
            {
                pendingStartNewGameAfterReload = false;
                BeginNewGameWithIntroCutscene();
            }
            else if (showMainMenuOnStart)
            {
                EnterMainMenu();
            }
            else
            {
                hasStartedSession = true;
                EnterGameplay();
            }
        }

        private void CachePlayer()
        {
            if (playerController == null) playerController = FindFirstObjectByType<FirstPersonController>();
            if (playerHealth == null) playerHealth = FindFirstObjectByType<PlayerHealth>();
        }

        private void Update()
        {
            Keyboard kb = Keyboard.current;
            if (kb == null) return;
            if (audioRefreshTimer <= 0f) { RefreshAudioSources(); audioRefreshTimer = 1f; }
            else audioRefreshTimer -= Time.unscaledDeltaTime;
            if (currentState == GameFlowState.Cutscene) return;
            if (currentState == GameFlowState.Settings && kb.bKey.wasPressedThisFrame)
            {
                if (GameHUDManager.HasInstance &&
                    GameHUDManager.Instance.TryCloseResetSettingsPopup())
                    return;

                CloseSettings();
                return;
            }
            if (!kb.escapeKey.wasPressedThisFrame) return;

            // Nhường Esc cho Puzzle Nối Mạch hoặc Bảng Mật Mã nếu chúng đang mở (hoặc vừa đóng trong cùng frame)
            if (lastEscConsumedFrame == Time.frameCount || CircuitPuzzleUI.IsPuzzleOpen || DoorController.IsPasscodePopupOpen)
            {
                return;
            }

            if (currentState == GameFlowState.Settings)
            {
                if (GameHUDManager.HasInstance &&
                    GameHUDManager.Instance.TryCloseResetSettingsPopup())
                    return;

                CloseSettings();
                return;
            }

            if (currentState == GameFlowState.MainMenu)
            {
                if (GameHUDManager.IsAnyOverlayPopupOpen)
                {
                    GameHUDManager.Instance.CloseAllOverlayPopups();
                }
                return;
            }

            if (currentState == GameFlowState.Playing)
            {
                // Nếu đang mở Popup trong game (Tài liệu, Xác nhận DNA, Túi đồ, Hướng dẫn) -> đóng popup trước
                if (GameHUDManager.IsAnyOverlayPopupOpen)
                {
                    GameHUDManager.Instance.CloseAllOverlayPopups();
                    return;
                }

                PauseGame();
            }
            else if (currentState == GameFlowState.Paused)
            {
                if (GameHUDManager.IsAnyOverlayPopupOpen)
                {
                    GameHUDManager.Instance.CloseAllOverlayPopups();
                    return;
                }
                ResumeGame();
            }
        }

        public void EnterMainMenu()
        {
            currentState = GameFlowState.MainMenu;
            Time.timeScale = 0f;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            GameHUDManager.Instance.ShowFlowScreen(GameFlowState.MainMenu);
        }

        public void StartNewGame()
        {
            if (currentState == GameFlowState.Cutscene) return;

            if (hasStartedSession)
            {
                pendingStartNewGameAfterReload = true;
                SaveManager.Instance.ResetPlayTimeForNewGame();
                Time.timeScale = 1f;
                SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
                return;
            }

            SaveManager.Instance.ResetPlayTimeForNewGame();
            BeginNewGameWithIntroCutscene();
        }

        private void BeginNewGameWithIntroCutscene()
        {
            hasStartedSession = true;
            currentState = GameFlowState.Cutscene;
            Time.timeScale = 0f;
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;

            GameHUDManager.Instance.CloseAllOverlayPopups();
            GameHUDManager.Instance.ShowFlowScreen(GameFlowState.Cutscene);
            IntroCutsceneController.Instance.PlayIntroThenWakeUp(CompleteIntroCutsceneAndEnterLab);
        }

        /// <summary>Phát cutscene kết thúc game rồi hiện màn hình kết thúc (EndingCanvas). Trả về false nếu chưa gán video kết thúc.</summary>
        public bool TryPlayEndingCutscene()
        {
            if (currentState == GameFlowState.Cutscene || !IntroCutsceneController.HasEndingClip()) return false;

            currentState = GameFlowState.Cutscene;
            Time.timeScale = 0f;
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;

            GameHUDManager.Instance.CloseAllOverlayPopups();
            GameHUDManager.Instance.ShowFlowScreen(GameFlowState.Cutscene);
            IntroCutsceneController.Instance.PlayEnding(ShowEndingScreen);
            return true;
        }

        /// <summary>
        /// Hiện EndingCanvas trong Scene sau video kết thúc; hai nút của nó đã được GameHUDManager gắn sẵn.
        /// Scene không có EndingCanvas thì về thẳng Main Menu.
        /// </summary>
        private void ShowEndingScreen()
        {
            GameObject endingCanvas = null;
            foreach (Canvas canvas in FindObjectsByType<Canvas>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                if (canvas.name == "EndingCanvas")
                {
                    endingCanvas = canvas.gameObject;
                    break;
                }
            }

            if (endingCanvas == null)
            {
                ReturnToMainMenu();
                return;
            }

            // Giữ trạng thái Cutscene: game vẫn đứng yên và HUD vẫn ẩn cho đến khi người chơi bấm nút.
            endingCanvas.SetActive(true);
            IntroCutsceneController.Instance.HideOverlay();
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        private void CompleteIntroCutsceneAndEnterLab()
        {
            EnterGameplay();
            GameHUDManager.Instance.ShowNotification("Tỉnh dậy trong Lab sơ cấp Tầng 1... Hãy tìm đồ đạc và mật mã thoát khỏi phòng.", 4.0f);
        }

        public void ContinueGame()
        {
            if (SaveManager.Instance.HasAnySave())
            {
                int slot = SaveManager.Instance.GetMostRecentSlotIndex();
                LoadGameFromSlot(slot);
                return;
            }

            hasStartedSession = true;
            EnterGameplay();
        }

        public void LoadGameFromSlot(int slotIndex)
        {
            if (SaveManager.Instance.LoadFromSlot(slotIndex))
            {
                hasStartedSession = true;
                EnterGameplay();
            }
        }

        public void PauseGame()
        {
            if (currentState != GameFlowState.Playing) return;
            currentState = GameFlowState.Paused;
            Time.timeScale = 0f;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            GameHUDManager.Instance.ShowFlowScreen(GameFlowState.Paused);
        }

        public void ResumeGame()
        {
            EnterGameplay();
        }

        public void OpenSettings()
        {
            // Chặn gọi lặp (ví dụ nút đã gắn OnClick trong Inspector và được bind thêm bằng code).
            // Nếu Settings đang mở thì tuyệt đối không ghi đè màn hình cần quay lại.
            if (currentState == GameFlowState.Settings)
                return;

            // Chỉ ghi nhớ nguồn mở Settings đúng một lần khi chuyển màn hình.
            if (currentState == GameFlowState.MainMenu || GameHUDManager.Instance.IsMainMenuVisible)
            {
                stateBeforeSettings = GameFlowState.MainMenu;
            }
            else if (currentState == GameFlowState.Paused)
            {
                stateBeforeSettings = GameFlowState.Paused;
            }
            else
            {
                Debug.LogWarning($"[GameFlowManager] OpenSettings được gọi từ trạng thái {currentState}; không mở Settings.");
                return;
            }

            currentState = GameFlowState.Settings;
            Time.timeScale = 0f;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            GameHUDManager.Instance.ShowFlowScreen(GameFlowState.Settings);
            GameHUDManager.Instance.RefreshSettingsPanel(this);
        }

        public void CloseSettings()
        {
            if (GameHUDManager.HasInstance)
                GameHUDManager.Instance.TryCloseResetSettingsPopup();

            SaveSettings();
            if (stateBeforeSettings == GameFlowState.MainMenu)
            {
                EnterMainMenu();
            }
            else
            {
                currentState = GameFlowState.Paused;
                Time.timeScale = 0f;
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
                GameHUDManager.Instance.ShowFlowScreen(GameFlowState.Paused);
            }
        }

        private void HandlePlayerDied()
        {
            currentState = GameFlowState.GameOver;
            Time.timeScale = 0f;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            GameHUDManager.Instance.CloseAllOverlayPopups();
            GameHUDManager.Instance.ShowFlowScreen(GameFlowState.GameOver);
        }

        public void ReloadFromCheckpoint()
        {
            CachePlayer();
            if (playerHealth != null)
            {
                playerHealth.RespawnAtCheckpoint();
            }
            EnterGameplay();
            string cpLabel = CheckpointSnapshotManager.HasInstance
                ? CheckpointSnapshotManager.Instance.CurrentCheckpointLabel
                : "Checkpoint gần nhất";
            GameHUDManager.Instance.ShowNotification($"Đã tải lại {cpLabel} — Toàn bộ cửa, quái vật và đồ vật đã quay về trạng thái lúc lưu.", 3.0f);
        }

        public void ReturnToMainMenu()
        {
            pendingStartNewGameAfterReload = false;
            Time.timeScale = 1f;
            SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
        }

        public void QuitGame()
        {
            SaveSettings();
#if UNITY_EDITOR
            UnityEditor.EditorApplication.isPlaying = false;
#else
            Application.Quit();
#endif
        }

        private void EnterGameplay()
        {
            currentState = GameFlowState.Playing;
            Time.timeScale = 1f;
            GameHUDManager.Instance.ShowFlowScreen(GameFlowState.Playing);
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }

        // =====================================================================
        // CÀI ĐẶT GAME (SETTINGS)
        // =====================================================================

        public void AdjustMouseSensitivity(float delta)
        {
            MouseSensitivity = Mathf.Clamp(Mathf.Round((MouseSensitivity + delta) * 100f) / 100f, 0.05f, 0.50f);
            ApplySettingsToRuntime();
            GameHUDManager.Instance.RefreshSettingsPanel(this);
        }

        public void ToggleInvertY()
        {
            InvertMouseY = !InvertMouseY;
            ApplySettingsToRuntime();
            GameHUDManager.Instance.RefreshSettingsPanel(this);
        }

        public void ToggleVSync()
        {
            VSyncEnabled = !VSyncEnabled;
            ApplySettingsToRuntime();
            GameHUDManager.Instance.RefreshSettingsPanel(this);
        }

        public void ResetSettingsToDefault()
        {
            MasterVolume = 1.0f;
            MouseSensitivity = 0.15f;
            InvertMouseY = false;
            QualityIndex = Mathf.Clamp(DefaultQualityIndex, 0, Mathf.Max(0, QualitySettings.names.Length - 1));
            VSyncEnabled = true;
            Brightness = 0.5f;
            SfxVolume = MusicVolume = DialogueVolume = 1f;
            WindowModeIndex = 0;
            ResolutionIndex = GetDefaultResolutionIndex();
            ShadowQualityIndex = 1;

            // Ưu tiên độ phân giải mặc định 1920 x 1080 nếu màn hình hỗ trợ.
            Resolution[] availableResolutions = GetAvailableResolutions();
            if (availableResolutions != null && availableResolutions.Length > 0)
            {
                for (int i = 0; i < availableResolutions.Length; i++)
                {
                    if (availableResolutions[i].width == 1920 &&
                        availableResolutions[i].height == 1080)
                    {
                        ResolutionIndex = i;
                        break;
                    }
                }
                ResolutionIndex = Mathf.Clamp(ResolutionIndex, 0, availableResolutions.Length - 1);
            }

            ApplySettingsToRuntime();
            SaveSettings();
            GameHUDManager.Instance.RefreshSettingsPanel(this);

            // Cập nhật ngay các Slider âm thanh đang hiển thị.
            AudioSettingsPageController audioPage =
                FindFirstObjectByType<AudioSettingsPageController>();

            if (audioPage != null)
            {
                audioPage.RefreshFromSettings(this);
            }

            // Refresh the manually-authored Page_Graphics labels after Reset Defaults.
            GraphicsSettingsPageController graphicsPage =
                FindFirstObjectByType<GraphicsSettingsPageController>();
            if (graphicsPage != null)
                graphicsPage.RefreshValues();
        }

        private void LoadSavedSettings()
        {
            MasterVolume = PlayerPrefs.GetFloat(PrefMasterVolume, 1.0f);
            MouseSensitivity = PlayerPrefs.GetFloat(PrefMouseSens, 0.15f);
            InvertMouseY = PlayerPrefs.GetInt(PrefInvertY, 0) == 1;
            int defaultQ = Mathf.Clamp(DefaultQualityIndex, 0, Mathf.Max(0, QualitySettings.names.Length - 1));
            QualityIndex = Mathf.Clamp(PlayerPrefs.GetInt(PrefQuality, defaultQ), 0, Mathf.Max(0, QualitySettings.names.Length - 1));
            VSyncEnabled = PlayerPrefs.GetInt(PrefVSync, 1) == 1;
            Brightness = PlayerPrefs.GetFloat(PrefBrightness, 0.5f);
            SfxVolume = PlayerPrefs.GetFloat(PrefSfxVolume, 1f);
            MusicVolume = PlayerPrefs.GetFloat(PrefMusicVolume, 1f);
            DialogueVolume = PlayerPrefs.GetFloat(PrefDialogueVolume, 1f);
            WindowModeIndex = PlayerPrefs.GetInt(PrefWindowMode, 0);
            ResolutionIndex = PlayerPrefs.GetInt(PrefResolution, GetDefaultResolutionIndex());
            ShadowQualityIndex = Mathf.Clamp(PlayerPrefs.GetInt(PrefShadowQuality, 1), 0, 2);
        }

        private void SaveSettings()
        {
            PlayerPrefs.SetFloat(PrefMasterVolume, MasterVolume);
            PlayerPrefs.SetFloat(PrefMouseSens, MouseSensitivity);
            PlayerPrefs.SetInt(PrefInvertY, InvertMouseY ? 1 : 0);
            PlayerPrefs.SetInt(PrefQuality, QualityIndex);
            PlayerPrefs.SetInt(PrefVSync, VSyncEnabled ? 1 : 0);
            PlayerPrefs.SetFloat(PrefBrightness, Brightness);
            PlayerPrefs.SetFloat(PrefSfxVolume, SfxVolume);
            PlayerPrefs.SetFloat(PrefMusicVolume, MusicVolume);
            PlayerPrefs.SetFloat(PrefDialogueVolume, DialogueVolume);
            PlayerPrefs.SetInt(PrefWindowMode, WindowModeIndex);
            PlayerPrefs.SetInt(PrefResolution, ResolutionIndex);
            PlayerPrefs.SetInt(PrefShadowQuality, ShadowQualityIndex);
            PlayerPrefs.Save();
        }

        private void ApplySettingsToRuntime()
        {
            AudioListener.volume = MasterVolume;
            QualitySettings.vSyncCount = VSyncEnabled ? 1 : 0;
            ApplyWindowMode();
            ApplyAudioChannelVolumes();

            // Apply the selected quality preset first. Unity may overwrite
            // shadow-related values when SetQualityLevel is called.
            if (QualityIndex >= 0 && QualityIndex < QualitySettings.names.Length)
            {
                QualitySettings.SetQualityLevel(QualityIndex, true);
            }

            // Apply the user's independent shadow-resolution choice AFTER
            // the preset so it is not overwritten by the quality level.
            QualitySettings.shadowResolution = ShadowQualityIndex <= 0 ? ShadowResolution.Low :
                ShadowQualityIndex == 1 ? ShadowResolution.Medium : ShadowResolution.High;

            CachePlayer();
            if (playerController != null)
            {
                playerController.SetMouseSensitivity(MouseSensitivity);
                playerController.SetInvertY(InvertMouseY);
            }
        }
        public void ApplyAndCloseSettings()
        {
            ApplySettingsToRuntime();
            SaveSettings();

            if (GameHUDManager.HasInstance)
            {
                GameHUDManager.Instance.RefreshSettingsPanel(this);
            }
        }

        public void SetMasterVolume(float value) { MasterVolume = Mathf.Clamp01(value); ApplySettingsToRuntime(); GameHUDManager.Instance.RefreshSettingsPanel(this); }
        public void SetSfxVolume(float value) { SfxVolume = Mathf.Clamp01(value); ApplyAudioChannelVolumes(); }
        public void SetMusicVolume(float value) { MusicVolume = Mathf.Clamp01(value); ApplyAudioChannelVolumes(); }
        public void SetDialogueVolume(float value) { DialogueVolume = Mathf.Clamp01(value); ApplyAudioChannelVolumes(); }
        public void SetBrightness(float value) { Brightness = Mathf.Clamp01(value); GameHUDManager.Instance.RefreshSettingsPanel(this); }

        public void CycleQualityPresetBy(int direction)
        {
            int count = Mathf.Max(1, QualitySettings.names.Length);
            QualityIndex = (QualityIndex + direction + count) % count;
            ApplySettingsToRuntime(); GameHUDManager.Instance.RefreshSettingsPanel(this);
        }

        public void CycleShadowQuality(int direction)
        {
            ShadowQualityIndex = (ShadowQualityIndex + direction + 3) % 3;
            ApplySettingsToRuntime(); GameHUDManager.Instance.RefreshSettingsPanel(this);
        }

        public void CycleWindowMode(int direction)
        {
            WindowModeIndex = (WindowModeIndex + direction + 3) % 3;
            ApplyWindowMode(); GameHUDManager.Instance.RefreshSettingsPanel(this);
        }

        public void CycleResolution(int direction)
        {
            Resolution[] list = GetAvailableResolutions();
            if (list.Length == 0) return;
            ResolutionIndex = (ResolutionIndex + direction + list.Length) % list.Length;
            ApplyWindowMode(); GameHUDManager.Instance.RefreshSettingsPanel(this);
        }

        // Lần đầu mở game (chưa lưu cài đặt): ưu tiên 1920x1080, màn hình không hỗ trợ thì lấy độ phân giải lớn nhất.
        // Không dùng phần tử 0 vì đó là mức thấp nhất (640x480), hình sẽ rất mờ.
        private int GetDefaultResolutionIndex()
        {
#if UNITY_WEBGL && !UNITY_EDITOR
            return 0;
#else
            Resolution[] list = GetAvailableResolutions();
            int best = 0;
            for (int i = 0; i < list.Length; i++)
            {
                if (list[i].width == 1920 && list[i].height == 1080) return i;
                if (list[i].width * list[i].height > list[best].width * list[best].height) best = i;
            }
            return best;
#endif
        }

        private Resolution[] GetAvailableResolutions()
        {
            Resolution[] all = Screen.resolutions;
            if (all == null || all.Length == 0) return new[] { Screen.currentResolution };
            List<Resolution> unique = new List<Resolution>();
            for (int i = 0; i < all.Length; i++)
            {
                bool exists = false;
                for (int j = 0; j < unique.Count; j++)
                    if (unique[j].width == all[i].width && unique[j].height == all[i].height) { exists = true; break; }
                if (!exists) unique.Add(all[i]);
            }
            return unique.ToArray();
        }

        private void ApplyWindowMode()
        {
            Resolution[] list = GetAvailableResolutions();
            Resolution chosen = list[Mathf.Clamp(ResolutionIndex, 0, list.Length - 1)];
            FullScreenMode mode = WindowModeIndex == 0 ? FullScreenMode.ExclusiveFullScreen :
                WindowModeIndex == 1 ? FullScreenMode.Windowed : FullScreenMode.FullScreenWindow;
            Screen.SetResolution(chosen.width, chosen.height, mode);
        }

        private void RefreshAudioSources()
        {
            AudioSource[] sources = FindObjectsByType<AudioSource>(FindObjectsSortMode.None);
            Transform audioMgrRoot = AudioManager.HasInstance ? AudioManager.Instance.transform : null;
            for (int i = 0; i < sources.Length; i++)
            {
                AudioSource src = sources[i];
                if (src == null || audioSourceBaseVolumes.ContainsKey(src)) continue;
                // AudioManager tự áp dụng MusicVolume & SfxVolume mượt cho crossfade/pool của nó
                if (audioMgrRoot != null && (src.transform == audioMgrRoot || src.transform.IsChildOf(audioMgrRoot))) continue;
                if (IntroCutsceneController.IsCutsceneAudioSource(src)) continue;
                audioSourceBaseVolumes[src] = src.volume;
                cachedAudioSources.Add(src);
            }
            ApplyAudioChannelVolumes();
        }

        private void ApplyAudioChannelVolumes()
        {
            for (int i = cachedAudioSources.Count - 1; i >= 0; i--)
            {
                AudioSource src = cachedAudioSources[i];
                if (src == null) { cachedAudioSources.RemoveAt(i); continue; }
                float baseVolume = audioSourceBaseVolumes.TryGetValue(src, out float v) ? v : src.volume;
                string category = src.outputAudioMixerGroup != null ? src.outputAudioMixerGroup.name : src.gameObject.name;
                float channel = 1f;
                if (category.IndexOf("music", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                    category.IndexOf("bgm", System.StringComparison.OrdinalIgnoreCase) >= 0) channel = MusicVolume;
                else if (category.IndexOf("dialog", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                    category.IndexOf("voice", System.StringComparison.OrdinalIgnoreCase) >= 0) channel = DialogueVolume;
                else if (category.IndexOf("sfx", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                    category.IndexOf("ambience", System.StringComparison.OrdinalIgnoreCase) >= 0 ||
                    category.IndexOf("effect", System.StringComparison.OrdinalIgnoreCase) >= 0) channel = SfxVolume;
                src.volume = baseVolume * channel;
            }
        }

    }
}
