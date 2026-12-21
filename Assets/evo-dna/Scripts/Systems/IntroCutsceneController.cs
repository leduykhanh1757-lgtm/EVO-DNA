using System;
using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using UnityEngine.Video;
using EvoDNA.Audio;
using EvoDNA.Player;

namespace EvoDNA.Systems
{
    /// <summary>
    /// Quản lý phát video Cutscene mở đầu (Assets/evo-dna/cutscene/cuts1.mp4) ngay khi người chơi
    /// bấm Bắt đầu game, kèm nút giữ [SPACE]/[ESC] để bỏ qua và hiệu ứng chớp mở mắt chân thực
    /// khi tỉnh dậy trong phòng Lab khởi đầu.
    /// </summary>
    public class IntroCutsceneController : MonoBehaviour
    {
        private const string CutsceneLibraryResourcePath = "EvoDNA_CutsceneLibrary";
        private const string EditorFallbackClipPath = "Assets/evo-dna/cutscene/cuts1.mp4";
        private const float HoldToSkipDuration = 0.85f;
        private const float PrepareTimeoutSeconds = 4.5f;

        // Bản web (WebGL) không phát được VideoClip, phải phát qua địa chỉ file.
        // CutsceneWebBuildProcessor tự chép 2 video này vào StreamingAssets khi build web.
        public const string WebVideoFolder = "Cutscenes";
        public const string WebIntroFileName = "intro.mp4";
        public const string WebEndingFileName = "ending.mp4";
        private const float WebPrepareTimeoutSeconds = 20f; // phải tải video qua mạng nên chờ lâu hơn

        private static IntroCutsceneController instance;

        public static bool HasInstance => instance != null;
        public static bool IsVideoPlaying => instance != null && instance.videoPlayer != null && instance.videoPlayer.isPlaying;
        public static bool IsPlayingIntro => instance != null && instance.isPlayingSequence;

        public static IntroCutsceneController Instance
        {
            get
            {
                if (instance == null)
                {
                    instance = FindFirstObjectByType<IntroCutsceneController>();
                    if (instance == null)
                    {
                        GameObject go = new GameObject("EvoDNA_IntroCutsceneController");
                        instance = go.AddComponent<IntroCutsceneController>();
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

        public static bool IsCutsceneVideoPlayer(VideoPlayer vp)
        {
            return instance != null && vp != null && vp == instance.videoPlayer;
        }

        public static bool IsCutsceneAudioSource(AudioSource src)
        {
            return instance != null && src != null && src == instance.videoAudioSource;
        }

        private bool isPlayingSequence;
        private Coroutine activeCoroutine;

        // Runtime UI & Video objects
        private GameObject canvasRoot;
        private Image backdropBlack;
        private RawImage videoDisplay;
        private AspectRatioFitter videoAspectFitter;
        private CanvasGroup skipHintGroup;
        private Image skipFillBar;
        private RawImage wakeVignetteImage;
        private Image wakeHazeImage;
        private RectTransform topEyelidRect;
        private RectTransform bottomEyelidRect;
        private Image fadeOverlay;

        private VideoPlayer videoPlayer;
        private AudioSource videoAudioSource;
        private RenderTexture videoRenderTexture;
        private Texture2D topEyelidTex;
        private Texture2D bottomEyelidTex;
        private Texture2D vignetteTex;

        private bool videoFinishedFlag;
        private bool videoErrorFlag;

        private void Awake()
        {
            if (instance != null && instance != this)
            {
                Destroy(gameObject);
                return;
            }
            instance = this;
        }

        private void OnDestroy()
        {
            CleanupRuntimeResources();
            if (instance == this) instance = null;
        }

        public void PlayIntroThenWakeUp(Action onComplete)
        {
            if (isPlayingSequence) return;
            isPlayingSequence = true;

            if (activeCoroutine != null)
            {
                StopCoroutine(activeCoroutine);
            }
            activeCoroutine = StartCoroutine(IntroAndWakeUpRoutine(onComplete));
        }

        private static bool IsWebBuild
        {
            get
            {
#if UNITY_WEBGL && !UNITY_EDITOR
                return true;
#else
                return false;
#endif
            }
        }

        private static string GetWebVideoUrl(string fileName)
        {
            return Application.streamingAssetsPath + "/" + WebVideoFolder + "/" + fileName;
        }

        /// <summary>Trong CutsceneLibrary đã gán video kết thúc game hay chưa.</summary>
        public static bool HasEndingClip()
        {
            if (IsWebBuild) return true;
            CutsceneLibrary lib = Resources.Load<CutsceneLibrary>(CutsceneLibraryResourcePath);
            return lib != null && lib.endingCutscene != null;
        }

        /// <summary>Phát video kết thúc game (giữ [SPACE]/[ESC] để bỏ qua). Màn hình vẫn đen khi gọi onComplete để chuyển về Main Menu không bị lóe.</summary>
        public void PlayEnding(Action onComplete)
        {
            if (isPlayingSequence) return;
            isPlayingSequence = true;

            if (activeCoroutine != null)
            {
                StopCoroutine(activeCoroutine);
            }
            activeCoroutine = StartCoroutine(EndingRoutine(onComplete));
        }

        /// <summary>Tắt lớp nền đen còn giữ lại sau video kết thúc để lộ màn hình phía dưới.</summary>
        public void HideOverlay()
        {
            if (canvasRoot != null) canvasRoot.SetActive(false);
        }

        private IEnumerator EndingRoutine(Action onComplete)
        {
            EnsureOverlayBuilt();
            canvasRoot.SetActive(true);
            backdropBlack.gameObject.SetActive(true);
            videoDisplay.gameObject.SetActive(false);
            skipHintGroup.alpha = 0f;
            skipHintGroup.gameObject.SetActive(false);
            SetWakeVisualsActive(false);
            SetFadeAlpha(1f);

            if (AudioManager.HasInstance)
            {
                AudioManager.Instance.SetCutsceneAudioMuted(true);
            }

            if (IsWebBuild)
            {
                yield return PlayVideoPhaseCoroutine(null, GetWebVideoUrl(WebEndingFileName));
            }
            else
            {
                CutsceneLibrary lib = Resources.Load<CutsceneLibrary>(CutsceneLibraryResourcePath);
                if (lib != null && lib.endingCutscene != null)
                {
                    yield return PlayVideoPhaseCoroutine(lib.endingCutscene);
                }
            }

            CleanupVideoResources();
            if (AudioManager.HasInstance)
            {
                AudioManager.Instance.SetCutsceneAudioMuted(false);
            }
            isPlayingSequence = false;
            activeCoroutine = null;
            onComplete?.Invoke();
        }

        private VideoClip ResolveIntroClip()
        {
            CutsceneLibrary lib = Resources.Load<CutsceneLibrary>(CutsceneLibraryResourcePath);
            if (lib != null && lib.introCutscene != null)
            {
                return lib.introCutscene;
            }

#if UNITY_EDITOR
            return UnityEditor.AssetDatabase.LoadAssetAtPath<VideoClip>(EditorFallbackClipPath);
#else
            return null;
#endif
        }

        private IEnumerator IntroAndWakeUpRoutine(Action onComplete)
        {
            EnsureOverlayBuilt();
            canvasRoot.SetActive(true);

            // Đưa về nền đen tuyệt đối trước khi tắt Main Menu để không bị lóe khung hình
            backdropBlack.gameObject.SetActive(true);
            videoDisplay.gameObject.SetActive(false);
            skipHintGroup.alpha = 0f;
            skipHintGroup.gameObject.SetActive(false);
            SetWakeVisualsActive(false);
            SetFadeAlpha(1f);

            if (AudioManager.HasInstance)
            {
                AudioManager.Instance.SetCutsceneAudioMuted(true);
            }

            VideoClip clip = IsWebBuild ? null : ResolveIntroClip();
            if (IsWebBuild)
            {
                yield return PlayVideoPhaseCoroutine(null, GetWebVideoUrl(WebIntroFileName));
            }
            else if (clip != null)
            {
                yield return PlayVideoPhaseCoroutine(clip);
            }
            else
            {
                Debug.LogWarning("[IntroCutsceneController] Không tìm thấy VideoClip cutscene mở đầu (cuts1.mp4). Chuyển thẳng sang hiệu ứng tỉnh dậy.");
            }

            // Giai đoạn 2: Tỉnh dậy trong phòng Lab khởi đầu với hiệu ứng chớp mở mắt
            yield return PlayWakeUpBlinkPhaseCoroutine();

            CleanupVideoResources();
            if (canvasRoot != null)
            {
                canvasRoot.SetActive(false);
            }

            isPlayingSequence = false;
            activeCoroutine = null;
            onComplete?.Invoke();
        }

        // Truyền clip khi chạy trong Editor / bản Windows, truyền webUrl (clip = null) khi chạy bản web.
        private IEnumerator PlayVideoPhaseCoroutine(VideoClip clip, string webUrl = null)
        {
            videoFinishedFlag = false;
            videoErrorFlag = false;

            bool useUrl = !string.IsNullOrEmpty(webUrl);
            int texW = clip != null && clip.width > 0 ? (int)clip.width : 1920;
            int texH = clip != null && clip.height > 0 ? (int)clip.height : 1080;
            texW = Mathf.Clamp(texW, 320, 3840);
            texH = Mathf.Clamp(texH, 180, 2160);

            CleanupVideoResources();
            videoRenderTexture = new RenderTexture(texW, texH, 0, RenderTextureFormat.ARGB32);
            videoRenderTexture.Create();

            // Xóa sạch RenderTexture về màu đen tránh rác khung hình đầu
            RenderTexture prevActive = RenderTexture.active;
            RenderTexture.active = videoRenderTexture;
            GL.Clear(true, true, Color.black);
            RenderTexture.active = prevActive;

            if (videoAudioSource == null)
            {
                GameObject audioObj = new GameObject("Cutscene_AudioSource");
                audioObj.transform.SetParent(transform, false);
                videoAudioSource = audioObj.AddComponent<AudioSource>();
                videoAudioSource.playOnAwake = false;
                videoAudioSource.loop = false;
                videoAudioSource.spatialBlend = 0f;
                videoAudioSource.ignoreListenerPause = true;
            }
            videoAudioSource.volume = 1f;

            if (videoPlayer == null)
            {
                GameObject vpObj = new GameObject("EvoDNA_IntroCutscenePlayer");
                vpObj.transform.SetParent(transform, false);
                videoPlayer = vpObj.AddComponent<VideoPlayer>();
                videoPlayer.playOnAwake = false;
                videoPlayer.loopPointReached += HandleVideoLoopPointReached;
                videoPlayer.errorReceived += HandleVideoErrorReceived;
            }

            videoPlayer.Stop();
            if (useUrl)
            {
                videoPlayer.source = VideoSource.Url;
                videoPlayer.url = webUrl;
            }
            else
            {
                videoPlayer.source = VideoSource.VideoClip;
                videoPlayer.clip = clip;
            }
            videoPlayer.isLooping = false;
            videoPlayer.skipOnDrop = true;
            videoPlayer.timeUpdateMode = VideoTimeUpdateMode.UnscaledGameTime;
            videoPlayer.renderMode = VideoRenderMode.RenderTexture;
            videoPlayer.targetTexture = videoRenderTexture;
            if (useUrl)
            {
                // Trình duyệt chỉ hỗ trợ phát tiếng trực tiếp, không đi qua AudioSource
                videoPlayer.audioOutputMode = VideoAudioOutputMode.Direct;
                videoPlayer.controlledAudioTrackCount = 1;
                videoPlayer.EnableAudioTrack(0, true);
                videoPlayer.SetDirectAudioVolume(0, AudioListener.volume);
            }
            else
            {
                videoPlayer.audioOutputMode = VideoAudioOutputMode.AudioSource;
                videoPlayer.EnableAudioTrack(0, true);
                videoPlayer.SetTargetAudioSource(0, videoAudioSource);
            }

            videoDisplay.texture = videoRenderTexture;
            videoAspectFitter.aspectRatio = texW / (float)texH;

            videoPlayer.Prepare();
            float prepareElapsed = 0f;
            float prepareTimeout = useUrl ? WebPrepareTimeoutSeconds : PrepareTimeoutSeconds;
            while (!videoPlayer.isPrepared && !videoErrorFlag && prepareElapsed < prepareTimeout)
            {
                prepareElapsed += Time.unscaledDeltaTime;
                yield return null;
            }

            if (videoErrorFlag || !videoPlayer.isPrepared)
            {
                yield break;
            }

            videoDisplay.gameObject.SetActive(true);
            skipHintGroup.gameObject.SetActive(true);
            skipHintGroup.alpha = 0f;
            if (skipFillBar != null) skipFillBar.rectTransform.anchorMax = new Vector2(0f, 1f);

            videoPlayer.Play();

            // Chờ 1 frame để frame video đầu tiên được render lên RenderTexture rồi mới fade-in
            yield return null;

            float elapsed = 0f;
            float fadeInDuration = 0.35f;
            float fadeOutDuration = 0.45f;
            float skipHoldTimer = 0f;
            bool userSkipped = false;
            double clipLength = videoPlayer.length > 0.1 ? videoPlayer.length : (clip != null ? clip.length : 0.0);

            while (!videoFinishedFlag && !videoErrorFlag)
            {
                float dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
                elapsed += dt;

                // Fade-in mượt từ màn đen lúc bắt đầu video
                if (elapsed <= fadeInDuration)
                {
                    SetFadeAlpha(1f - Mathf.Clamp01(elapsed / fadeInDuration));
                }
                else
                {
                    SetFadeAlpha(0f);
                }

                // Hiện nhẹ gợi ý bỏ qua sau 1.4s
                if (elapsed > 1.4f)
                {
                    float hintAlpha = Mathf.Clamp01((elapsed - 1.4f) / 0.6f) * 0.82f;
                    skipHintGroup.alpha = skipHoldTimer > 0f ? 1f : hintAlpha;
                }

                // Kiểm tra giữ [SPACE] hoặc [ESC] để bỏ qua cutscene
                Keyboard kb = Keyboard.current;
                bool holdingSkip = kb != null && (kb.spaceKey.isPressed || kb.escapeKey.isPressed);
                if (holdingSkip)
                {
                    if (kb.escapeKey.wasPressedThisFrame)
                    {
                        GameFlowManager.ConsumeEscapeThisFrame();
                    }
                    skipHoldTimer += dt;
                    if (skipFillBar != null)
                    {
                        skipFillBar.rectTransform.anchorMax = new Vector2(Mathf.Clamp01(skipHoldTimer / HoldToSkipDuration), 1f);
                    }
                    if (skipHoldTimer >= HoldToSkipDuration)
                    {
                        userSkipped = true;
                        break;
                    }
                }
                else if (skipHoldTimer > 0f)
                {
                    skipHoldTimer = Mathf.Max(0f, skipHoldTimer - dt * 2.5f);
                    if (skipFillBar != null)
                    {
                        skipFillBar.rectTransform.anchorMax = new Vector2(Mathf.Clamp01(skipHoldTimer / HoldToSkipDuration), 1f);
                    }
                }

                // Bắt đầu fade-out mượt trước khi kết thúc clip 0.45s
                if (clipLength > 1.0 && videoPlayer.isPlaying && videoPlayer.time >= clipLength - fadeOutDuration)
                {
                    break;
                }

                // Bảo vệ nếu VideoPlayer tự dừng sớm vì hết clip
                // (isPaused = Unity tạm dừng video khi người chơi Alt+Tab ra ngoài -> chờ quay lại, không bỏ qua cutscene)
                if (elapsed > 0.6f && !videoPlayer.isPlaying && !videoPlayer.isPaused)
                {
                    break;
                }

                yield return null;
            }

            // Fade-out mượt về đen cùng với giảm nhỏ âm thanh cutscene
            float outDuration = userSkipped ? 0.35f : fadeOutDuration;
            float outElapsed = 0f;
            float startFade = fadeOverlay.color.a;
            float startHintAlpha = skipHintGroup.alpha;
            float startVol = videoAudioSource != null ? videoAudioSource.volume : 1f;

            while (outElapsed < outDuration)
            {
                float dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
                outElapsed += dt;
                float t = Mathf.Clamp01(outElapsed / outDuration);
                SetFadeAlpha(Mathf.Lerp(startFade, 1f, t));
                skipHintGroup.alpha = Mathf.Lerp(startHintAlpha, 0f, t * 1.5f);
                if (videoAudioSource != null)
                {
                    videoAudioSource.volume = Mathf.Lerp(startVol, 0f, t);
                }
                if (useUrl)
                {
                    videoPlayer.SetDirectAudioVolume(0, Mathf.Lerp(AudioListener.volume, 0f, t));
                }
                yield return null;
            }

            SetFadeAlpha(1f);
            skipHintGroup.alpha = 0f;
            skipHintGroup.gameObject.SetActive(false);

            if (videoPlayer != null && videoPlayer.isPlaying)
            {
                videoPlayer.Stop();
            }
            if (videoAudioSource != null)
            {
                videoAudioSource.Stop();
                videoAudioSource.volume = 1f;
            }
            videoDisplay.gameObject.SetActive(false);
        }

        private IEnumerator PlayWakeUpBlinkPhaseCoroutine()
        {
            // Bật lại đồng hồ thế giới và âm thanh nền phòng Lab tối
            Time.timeScale = 1f;
            if (AudioManager.HasInstance)
            {
                AudioManager.Instance.SetCutsceneAudioMuted(false);
            }

            FirstPersonController fp = FindFirstObjectByType<FirstPersonController>();
            Transform camRoot = fp != null ? fp.CameraRoot : null;
            Quaternion wakeStartRot = Quaternion.Euler(11f, 0f, 2.6f);
            Quaternion wakeEndRot = Quaternion.identity;
            if (camRoot != null)
            {
                camRoot.localRotation = wakeStartRot;
            }

            // Khóa màn đen bằng 2 mí mắt khép kín trước khi tắt lớp nền đen video -> chuyển cảnh mượt không lóe
            SetWakeVisualsActive(true);
            ApplyEyelidsState(openAmount: 0f, hazeAlpha: 0.85f, vignetteAlpha: 0.90f);
            backdropBlack.gameObject.SetActive(false);
            SetFadeAlpha(0f);

            const float totalDuration = 3.15f;
            float t = 0f;

            while (t < totalDuration)
            {
                t += Mathf.Min(Time.deltaTime, 0.05f);

                float openAmount;
                float hazeAlpha;
                float vignetteAlpha;
                float headLiftProgress;

                if (t < 0.30f)
                {
                    // Khoảng lặng tối ngắn khi vừa tỉnh ý thức
                    openAmount = 0f;
                    hazeAlpha = 0.85f;
                    vignetteAlpha = 0.90f;
                    headLiftProgress = 0f;
                }
                else if (t < 0.95f)
                {
                    // Nhịp 1: Hé mắt chậm lờ đờ
                    float u = SmoothStep01((t - 0.30f) / 0.65f);
                    openAmount = Mathf.Lerp(0f, 0.34f, u);
                    hazeAlpha = Mathf.Lerp(0.85f, 0.52f, u);
                    vignetteAlpha = Mathf.Lerp(0.90f, 0.82f, u);
                    headLiftProgress = Mathf.Lerp(0f, 0.25f, u);
                }
                else if (t < 1.28f)
                {
                    // Nhịp 1: Nhắm lại nặng nề
                    float u = SmoothStep01((t - 0.95f) / 0.33f);
                    openAmount = Mathf.Lerp(0.34f, 0.02f, u);
                    hazeAlpha = Mathf.Lerp(0.52f, 0.72f, u);
                    vignetteAlpha = 0.82f;
                    headLiftProgress = 0.25f;
                }
                else if (t < 1.98f)
                {
                    // Nhịp 2: Mở mắt rộng hơn, nhìn rõ căn phòng Lab
                    float u = SmoothStep01((t - 1.28f) / 0.70f);
                    openAmount = Mathf.Lerp(0.02f, 0.72f, u);
                    hazeAlpha = Mathf.Lerp(0.72f, 0.24f, u);
                    vignetteAlpha = Mathf.Lerp(0.82f, 0.55f, u);
                    headLiftProgress = Mathf.Lerp(0.25f, 0.76f, u);
                }
                else if (t < 2.16f)
                {
                    // Nhịp 2: Chớp mắt nhanh tự nhiên
                    float u = SmoothStep01((t - 1.98f) / 0.18f);
                    openAmount = Mathf.Lerp(0.72f, 0.05f, u);
                    hazeAlpha = Mathf.Lerp(0.24f, 0.42f, u);
                    vignetteAlpha = 0.55f;
                    headLiftProgress = 0.76f;
                }
                else
                {
                    // Nhịp 3: Mở hẳn mắt, tầm nhìn trong rõ hoàn toàn
                    float raw = Mathf.Clamp01((t - 2.16f) / (totalDuration - 2.16f));
                    float easeOut = 1f - Mathf.Pow(1f - raw, 3f);
                    openAmount = Mathf.Lerp(0.05f, 1.12f, easeOut);
                    hazeAlpha = Mathf.Lerp(0.42f, 0f, easeOut);
                    vignetteAlpha = Mathf.Lerp(0.55f, 0f, easeOut);
                    headLiftProgress = Mathf.Lerp(0.76f, 1f, easeOut);
                }

                ApplyEyelidsState(openAmount, hazeAlpha, vignetteAlpha);

                if (camRoot != null)
                {
                    camRoot.localRotation = Quaternion.Slerp(wakeStartRot, wakeEndRot, headLiftProgress);
                }

                yield return null;
            }

            if (camRoot != null)
            {
                camRoot.localRotation = wakeEndRot;
            }
            SetWakeVisualsActive(false);
        }

        private void ApplyEyelidsState(float openAmount, float hazeAlpha, float vignetteAlpha)
        {
            float shift = Mathf.Clamp(openAmount, 0f, 1.25f) * 0.92f;

            if (topEyelidRect != null)
            {
                topEyelidRect.anchorMin = new Vector2(0f, 0.14f + shift);
                topEyelidRect.anchorMax = new Vector2(1f, 1.05f + shift);
                topEyelidRect.offsetMin = Vector2.zero;
                topEyelidRect.offsetMax = Vector2.zero;
            }

            if (bottomEyelidRect != null)
            {
                bottomEyelidRect.anchorMin = new Vector2(0f, -0.05f - shift);
                bottomEyelidRect.anchorMax = new Vector2(1f, 0.86f - shift);
                bottomEyelidRect.offsetMin = Vector2.zero;
                bottomEyelidRect.offsetMax = Vector2.zero;
            }

            if (wakeHazeImage != null)
            {
                Color c = wakeHazeImage.color;
                c.a = Mathf.Clamp01(hazeAlpha);
                wakeHazeImage.color = c;
            }

            if (wakeVignetteImage != null)
            {
                Color c = wakeVignetteImage.color;
                c.a = Mathf.Clamp01(vignetteAlpha);
                wakeVignetteImage.color = c;
            }
        }

        private void SetWakeVisualsActive(bool active)
        {
            if (wakeVignetteImage != null) wakeVignetteImage.gameObject.SetActive(active);
            if (wakeHazeImage != null) wakeHazeImage.gameObject.SetActive(active);
            if (topEyelidRect != null) topEyelidRect.gameObject.SetActive(active);
            if (bottomEyelidRect != null) bottomEyelidRect.gameObject.SetActive(active);
        }

        private void SetFadeAlpha(float alpha)
        {
            if (fadeOverlay == null) return;
            Color c = fadeOverlay.color;
            c.a = Mathf.Clamp01(alpha);
            fadeOverlay.color = c;
            fadeOverlay.gameObject.SetActive(c.a > 0.001f);
        }

        private void HandleVideoLoopPointReached(VideoPlayer source)
        {
            videoFinishedFlag = true;
        }

        private void HandleVideoErrorReceived(VideoPlayer source, string message)
        {
            videoErrorFlag = true;
            Debug.LogWarning($"[IntroCutsceneController] Lỗi phát video cutscene: {message}");
        }

        private void EnsureOverlayBuilt()
        {
            if (canvasRoot != null) return;

            canvasRoot = new GameObject("EvoDNA_IntroCutsceneCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler));
            canvasRoot.transform.SetParent(transform, false);

            Canvas canvas = canvasRoot.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 500;

            CanvasScaler scaler = canvasRoot.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            scaler.matchWidthOrHeight = 0.5f;

            // 1. Nền đen tuyệt đối cho video letterbox
            backdropBlack = CreateFullStretchImage("BackdropBlack", canvasRoot.transform, Color.black);

            // 2. Màn hình phát Video
            GameObject videoObj = new GameObject("VideoDisplay", typeof(RectTransform), typeof(RawImage), typeof(AspectRatioFitter));
            videoObj.transform.SetParent(canvasRoot.transform, false);
            StretchFull(videoObj.GetComponent<RectTransform>());
            videoDisplay = videoObj.GetComponent<RawImage>();
            videoDisplay.color = Color.white;
            videoDisplay.raycastTarget = false;
            videoAspectFitter = videoObj.GetComponent<AspectRatioFitter>();
            videoAspectFitter.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
            videoAspectFitter.aspectRatio = 16f / 9f;

            // 3. Gợi ý giữ phím để bỏ qua (góc dưới phải)
            GameObject skipObj = new GameObject("SkipHintGroup", typeof(RectTransform), typeof(CanvasGroup), typeof(Image));
            skipObj.transform.SetParent(canvasRoot.transform, false);
            RectTransform skipRt = skipObj.GetComponent<RectTransform>();
            skipRt.anchorMin = new Vector2(1f, 0f);
            skipRt.anchorMax = new Vector2(1f, 0f);
            skipRt.pivot = new Vector2(1f, 0f);
            skipRt.anchoredPosition = new Vector2(-42f, 34f);
            skipRt.sizeDelta = new Vector2(360f, 44f);
            Image skipBg = skipObj.GetComponent<Image>();
            skipBg.color = new Color(0.02f, 0.03f, 0.05f, 0.62f);
            skipBg.raycastTarget = false;
            skipHintGroup = skipObj.GetComponent<CanvasGroup>();
            skipHintGroup.alpha = 0f;

            Font uiFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            if (uiFont == null) uiFont = Resources.GetBuiltinResource<Font>("Arial.ttf");

            GameObject skipTextObj = new GameObject("SkipLabel", typeof(RectTransform), typeof(Text));
            skipTextObj.transform.SetParent(skipObj.transform, false);
            RectTransform stRt = skipTextObj.GetComponent<RectTransform>();
            stRt.anchorMin = new Vector2(0f, 0.18f);
            stRt.anchorMax = new Vector2(1f, 1f);
            stRt.offsetMin = new Vector2(10f, 0f);
            stRt.offsetMax = new Vector2(-10f, 0f);
            Text skipText = skipTextObj.GetComponent<Text>();
            skipText.font = uiFont;
            skipText.fontSize = 16;
            skipText.alignment = TextAnchor.MiddleCenter;
            skipText.color = new Color(0.92f, 0.96f, 0.98f, 0.95f);
            skipText.text = "Giữ [SPACE] hoặc [ESC] để bỏ qua";
            skipText.raycastTarget = false;

            GameObject barBgObj = new GameObject("SkipBarBg", typeof(RectTransform), typeof(Image));
            barBgObj.transform.SetParent(skipObj.transform, false);
            RectTransform barBgRt = barBgObj.GetComponent<RectTransform>();
            barBgRt.anchorMin = new Vector2(0f, 0f);
            barBgRt.anchorMax = new Vector2(1f, 0f);
            barBgRt.pivot = new Vector2(0.5f, 0f);
            barBgRt.anchoredPosition = Vector2.zero;
            barBgRt.sizeDelta = new Vector2(0f, 4f);
            Image barBgImg = barBgObj.GetComponent<Image>();
            barBgImg.color = new Color(1f, 1f, 1f, 0.16f);
            barBgImg.raycastTarget = false;

            GameObject barFillObj = new GameObject("SkipBarFill", typeof(RectTransform), typeof(Image));
            barFillObj.transform.SetParent(barBgObj.transform, false);
            RectTransform barFillRt = barFillObj.GetComponent<RectTransform>();
            barFillRt.anchorMin = Vector2.zero;
            barFillRt.anchorMax = new Vector2(0f, 1f);
            barFillRt.offsetMin = Vector2.zero;
            barFillRt.offsetMax = Vector2.zero;
            skipFillBar = barFillObj.GetComponent<Image>();
            skipFillBar.color = new Color(0.24f, 0.92f, 0.88f, 0.95f);
            skipFillBar.raycastTarget = false;

            // 4. Các lớp hiệu ứng tỉnh dậy chớp mở mắt (Vignette + Mờ tối + 2 Mí mắt cong mềm)
            vignetteTex = CreateVignetteTexture(128, 128);
            topEyelidTex = CreateEyelidTexture(256, 128, isTopLid: true);
            bottomEyelidTex = CreateEyelidTexture(256, 128, isTopLid: false);

            GameObject vigObj = new GameObject("WakeVignette", typeof(RectTransform), typeof(RawImage));
            vigObj.transform.SetParent(canvasRoot.transform, false);
            StretchFull(vigObj.GetComponent<RectTransform>());
            wakeVignetteImage = vigObj.GetComponent<RawImage>();
            wakeVignetteImage.texture = vignetteTex;
            wakeVignetteImage.color = new Color(1f, 1f, 1f, 0f);
            wakeVignetteImage.raycastTarget = false;

            wakeHazeImage = CreateFullStretchImage("WakeHazeOverlay", canvasRoot.transform, new Color(0.01f, 0.015f, 0.02f, 0f));

            GameObject topObj = new GameObject("TopEyelid", typeof(RectTransform), typeof(RawImage));
            topObj.transform.SetParent(canvasRoot.transform, false);
            topEyelidRect = topObj.GetComponent<RectTransform>();
            RawImage topImg = topObj.GetComponent<RawImage>();
            topImg.texture = topEyelidTex;
            topImg.color = Color.white;
            topImg.raycastTarget = false;

            GameObject botObj = new GameObject("BottomEyelid", typeof(RectTransform), typeof(RawImage));
            botObj.transform.SetParent(canvasRoot.transform, false);
            bottomEyelidRect = botObj.GetComponent<RectTransform>();
            RawImage botImg = botObj.GetComponent<RawImage>();
            botImg.texture = bottomEyelidTex;
            botImg.color = Color.white;
            botImg.raycastTarget = false;

            // 5. Lớp Fade đen trên cùng cho đầu/cuối video
            fadeOverlay = CreateFullStretchImage("CutsceneFadeOverlay", canvasRoot.transform, Color.black);
        }

        private static Image CreateFullStretchImage(string name, Transform parent, Color color)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            StretchFull(go.GetComponent<RectTransform>());
            Image img = go.GetComponent<Image>();
            img.color = color;
            img.raycastTarget = false;
            return img;
        }

        private static void StretchFull(RectTransform rt)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
        }

        private static float SmoothStep01(float x)
        {
            float c = Mathf.Clamp01(x);
            return c * c * (3f - 2f * c);
        }

        private static Texture2D CreateEyelidTexture(int width, int height, bool isTopLid)
        {
            Texture2D tex = new Texture2D(width, height, TextureFormat.RGBA32, mipChain: false);
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;

            Color32[] pixels = new Color32[width * height];
            const float featherWidth = 0.24f;

            for (int y = 0; y < height; y++)
            {
                float vNorm = y / (float)(height - 1);
                float edgeProgress = isTopLid ? vNorm : (1f - vNorm);

                for (int x = 0; x < width; x++)
                {
                    float u = (x / (float)(width - 1)) * 2f - 1f;
                    // Tạo đường cong vòng cung tự nhiên của mí mắt (giữa mở rộng hơn khóe mắt)
                    float arch = 0.14f * (1f - u * u);
                    float a = SmoothStep01((edgeProgress - arch) / featherWidth);
                    byte alphaByte = (byte)Mathf.RoundToInt(a * 255f);
                    pixels[y * width + x] = new Color32(0, 0, 0, alphaByte);
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(updateMipmaps: false, makeNoLongerReadable: true);
            return tex;
        }

        private static Texture2D CreateVignetteTexture(int width, int height)
        {
            Texture2D tex = new Texture2D(width, height, TextureFormat.RGBA32, mipChain: false);
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;

            Color32[] pixels = new Color32[width * height];
            for (int y = 0; y < height; y++)
            {
                float v = (y / (float)(height - 1)) * 2f - 1f;
                for (int x = 0; x < width; x++)
                {
                    float u = (x / (float)(width - 1)) * 2f - 1f;
                    float dist = Mathf.Sqrt(u * u * 0.72f + v * v * 1.15f);
                    float a = SmoothStep01((dist - 0.52f) / 0.72f) * 0.88f;
                    pixels[y * width + x] = new Color32(0, 0, 0, (byte)Mathf.RoundToInt(a * 255f));
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(updateMipmaps: false, makeNoLongerReadable: true);
            return tex;
        }

        private void CleanupVideoResources()
        {
            if (videoPlayer != null)
            {
                if (videoPlayer.isPlaying) videoPlayer.Stop();
                videoPlayer.targetTexture = null;
            }
            if (videoDisplay != null)
            {
                videoDisplay.texture = null;
            }
            if (videoRenderTexture != null)
            {
                videoRenderTexture.Release();
                Destroy(videoRenderTexture);
                videoRenderTexture = null;
            }
        }

        private void CleanupRuntimeResources()
        {
            CleanupVideoResources();
            if (videoPlayer != null)
            {
                videoPlayer.loopPointReached -= HandleVideoLoopPointReached;
                videoPlayer.errorReceived -= HandleVideoErrorReceived;
            }
            if (topEyelidTex != null) { Destroy(topEyelidTex); topEyelidTex = null; }
            if (bottomEyelidTex != null) { Destroy(bottomEyelidTex); bottomEyelidTex = null; }
            if (vignetteTex != null) { Destroy(vignetteTex); vignetteTex = null; }
        }
    }
}
