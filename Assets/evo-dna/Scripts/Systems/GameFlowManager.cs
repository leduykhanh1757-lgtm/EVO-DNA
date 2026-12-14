using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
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
        Settings = 4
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
        private const string PrefVSync = "EvoDNA_VSync";

        private static GameFlowManager instance;
        private static int lastEscConsumedFrame = -1;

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

        public static GameFlowState CurrentState => instance != null ? instance.currentState : GameFlowState.Playing;
        public static bool IsGameplayBlocked => instance != null && instance.currentState != GameFlowState.Playing;
        public static bool HasStartedSession => instance != null && instance.hasStartedSession;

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

            if (showMainMenuOnStart)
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
            if (kb == null || !kb.escapeKey.wasPressedThisFrame) return;

            // Nhường Esc cho Puzzle Nối Mạch hoặc Bảng Mật Mã nếu chúng đang mở (hoặc vừa đóng trong cùng frame)
            if (lastEscConsumedFrame == Time.frameCount || CircuitPuzzleUI.IsPuzzleOpen || DoorController.IsPasscodePopupOpen)
            {
                return;
            }

            if (currentState == GameFlowState.Settings)
            {
                CloseSettings();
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
            if (hasStartedSession)
            {
                Time.timeScale = 1f;
                SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
                return;
            }

            hasStartedSession = true;
            EnterGameplay();
            GameHUDManager.Instance.ShowNotification("Tỉnh dậy trong Lab sơ cấp Tầng 1... Hãy tìm đồ đạc và mật mã thoát khỏi phòng.", 4.0f);
        }

        public void ContinueGame()
        {
            hasStartedSession = true;
            EnterGameplay();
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
            stateBeforeSettings = (currentState == GameFlowState.MainMenu) ? GameFlowState.MainMenu : GameFlowState.Paused;
            currentState = GameFlowState.Settings;
            Time.timeScale = 0f;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            GameHUDManager.Instance.ShowFlowScreen(GameFlowState.Settings);
            GameHUDManager.Instance.RefreshSettingsPanel(this);
        }

        public void CloseSettings()
        {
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

        public void AdjustMasterVolume(float delta)
        {
            MasterVolume = Mathf.Clamp01(Mathf.Round((MasterVolume + delta) * 10f) / 10f);
            ApplySettingsToRuntime();
            GameHUDManager.Instance.RefreshSettingsPanel(this);
        }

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

        public void CycleQualityPreset()
        {
            int maxLevels = Mathf.Max(1, QualitySettings.names.Length);
            QualityIndex = (QualityIndex + 1) % maxLevels;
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
            QualityIndex = Mathf.Clamp(1, 0, Mathf.Max(0, QualitySettings.names.Length - 1));
            VSyncEnabled = true;
            ApplySettingsToRuntime();
            SaveSettings();
            GameHUDManager.Instance.RefreshSettingsPanel(this);
        }

        private void LoadSavedSettings()
        {
            MasterVolume = PlayerPrefs.GetFloat(PrefMasterVolume, 1.0f);
            MouseSensitivity = PlayerPrefs.GetFloat(PrefMouseSens, 0.15f);
            InvertMouseY = PlayerPrefs.GetInt(PrefInvertY, 0) == 1;
            int defaultQ = Mathf.Clamp(QualitySettings.GetQualityLevel(), 0, Mathf.Max(0, QualitySettings.names.Length - 1));
            QualityIndex = Mathf.Clamp(PlayerPrefs.GetInt(PrefQuality, defaultQ), 0, Mathf.Max(0, QualitySettings.names.Length - 1));
            VSyncEnabled = PlayerPrefs.GetInt(PrefVSync, 1) == 1;
        }

        private void SaveSettings()
        {
            PlayerPrefs.SetFloat(PrefMasterVolume, MasterVolume);
            PlayerPrefs.SetFloat(PrefMouseSens, MouseSensitivity);
            PlayerPrefs.SetInt(PrefInvertY, InvertMouseY ? 1 : 0);
            PlayerPrefs.SetInt(PrefQuality, QualityIndex);
            PlayerPrefs.SetInt(PrefVSync, VSyncEnabled ? 1 : 0);
            PlayerPrefs.Save();
        }

        private void ApplySettingsToRuntime()
        {
            AudioListener.volume = MasterVolume;
            QualitySettings.vSyncCount = VSyncEnabled ? 1 : 0;
            if (QualityIndex >= 0 && QualityIndex < QualitySettings.names.Length)
            {
                QualitySettings.SetQualityLevel(QualityIndex, true);
            }

            CachePlayer();
            if (playerController != null)
            {
                playerController.SetMouseSensitivity(MouseSensitivity);
                playerController.SetInvertY(InvertMouseY);
            }
        }
    }
}
