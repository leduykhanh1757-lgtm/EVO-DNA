using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using TMPro;
using EvoDNA.Interaction;

namespace EvoDNA.UI
{
    /// <summary>
    /// Scene-based UI for MiniQuest3. The panel, labels, cells and close button
    /// are authored in the Unity Scene. Wire graphics are generated as child
    /// Images of each existing cell, following the same visual approach as
    /// CircuitPuzzleUI (MiniQuest2).
    /// </summary>
    public class GeneratorPuzzleUI : MonoBehaviour
    {
        [Header("Scene UI (auto-found by exact hierarchy names if left empty)")]
        [SerializeField] private GameObject popupRoot;
        [SerializeField] private TMP_Text progressText;
        [SerializeField] private TMP_Text statusText;
        [SerializeField] private Button closeButton;
        [SerializeField] private Transform puzzleGrid;

        [Header("Puzzle")]
        [SerializeField] private GeneratorPuzzle puzzle;

        [Header("Wire Appearance")]
        [SerializeField, Range(4f, 20f)] private float wireThickness = 13f;
        [SerializeField] private Color cellColor = new Color32(126, 61, 61, 255);
        [SerializeField] private Color visitedCellColor = new Color32(151, 66, 66, 255);
        [SerializeField] private Color wireColor = new Color32(255, 43, 43, 255);
        [SerializeField] private bool showStartOuter = false;
        [SerializeField] private bool showStartRing = true;
        [SerializeField] private bool showStartCore = false;

        [Header("Completion")]
        [SerializeField] private float completionDelay = 1.2f;

        private const int GridSize = 4;
        private readonly CellVisual[,] cells = new CellVisual[GridSize, GridSize];
        private bool isReady;
        private bool isOpen;
        private bool isDragging;
        private float completionTimer = -1f;
        private Action onSolved;

        private CursorLockMode previousCursorLock;
        private bool previousCursorVisible;
        private float previousTimeScale;

        private static Sprite roundedCellSprite;
        private static Sprite roundedWireSprite;
        private static Sprite solidCircleSprite;
        private static Sprite ringCircleSprite;

        private sealed class CellVisual
        {
            public Image background;
            public Image up;
            public Image down;
            public Image left;
            public Image right;
            public Image center;
            public Image startOuter;
            public Image startRing;
            public Image startCore;
        }

        public bool IsOpen => isOpen;
        public bool IsReady => isReady;

        private void Awake()
        {
            // Resolve a same-object reference early, but do not initialize the
            // scene UI here: GeneratorPuzzle initializes TotalCells in Awake,
            // and Unity does not guarantee Awake order between components.
            if (puzzle == null)
                puzzle = GetComponent<GeneratorPuzzle>();
        }

        private void Start()
        {
            // Start runs after all active scene objects have completed Awake.
            // This ensures GeneratorPuzzle.TotalCells has already been counted.
            InitializeSceneUI();
        }

        private void InitializeSceneUI()
        {
            Transform canvas = GameObject.Find("MiniQuest3Canvas")?.transform;
            if (canvas == null)
            {
                Debug.LogError("[GeneratorPuzzleUI] Không tìm thấy MiniQuest3Canvas.");
                return;
            }

            if (popupRoot == null)
                popupRoot = canvas.Find("MiniQuest3Root")?.gameObject;
            if (popupRoot == null)
            {
                Debug.LogError("[GeneratorPuzzleUI] Không tìm thấy MiniQuest3Root.");
                return;
            }

            Transform panel = popupRoot.transform.Find("PuzzlePanel");
            if (panel == null)
            {
                Debug.LogError("[GeneratorPuzzleUI] Không tìm thấy PuzzlePanel.");
                return;
            }

            if (progressText == null)
                progressText = FindDescendant(panel, "ProgressText")?.GetComponent<TMP_Text>();
            if (statusText == null)
                statusText = FindDescendant(panel, "StatusText")?.GetComponent<TMP_Text>();
            if (puzzleGrid == null)
                puzzleGrid = FindDescendant(panel, "PuzzleGrid");

            // CloseButton may be a direct child of MiniQuest3Root rather than
            // PuzzlePanel (as in the current Scene hierarchy). Search both.
            if (closeButton == null)
            {
                Transform closeTransform = FindDescendant(panel, "CloseButton");
                if (closeTransform == null)
                    closeTransform = FindDescendant(popupRoot.transform, "CloseButton");
                if (closeTransform != null)
                    closeButton = closeTransform.GetComponent<Button>();
            }

            if (puzzle == null)
                puzzle = FindObjectOfType<GeneratorPuzzle>();

            if (progressText == null || statusText == null || closeButton == null || puzzleGrid == null || puzzle == null)
            {
                Debug.LogError("[GeneratorPuzzleUI] Thiếu ProgressText, StatusText, CloseButton, PuzzleGrid hoặc GeneratorPuzzle. Kiểm tra Hierarchy/Inspector.");
                return;
            }

            EnsureSprites();
            int foundCells = 0;
            for (int y = 0; y < GridSize; y++)
            {
                for (int x = 0; x < GridSize; x++)
                {
                    if (!puzzle.IsValidCell(new Vector2Int(x, y)))
                        continue;

                    Transform cellTransform = puzzleGrid.Find($"Cell_{x}_{y}");
                    if (cellTransform == null)
                    {
                        Debug.LogError($"[GeneratorPuzzleUI] Không tìm thấy Cell_{x}_{y} trong PuzzleGrid.");
                        continue;
                    }

                    Image bg = cellTransform.GetComponent<Image>();
                    if (bg == null)
                    {
                        Debug.LogError($"[GeneratorPuzzleUI] Cell_{x}_{y} chưa có Image component.");
                        continue;
                    }

                    bg.raycastTarget = true;
                    GeneratorCellPointer pointer = cellTransform.GetComponent<GeneratorCellPointer>();
                    if (pointer == null)
                        pointer = cellTransform.gameObject.AddComponent<GeneratorCellPointer>();
                    pointer.Bind(this, x, y);

                    cells[x, y] = BuildCellVisual(cellTransform, bg);
                    foundCells++;
                }
            }

            if (foundCells != puzzle.TotalCells)
            {
                Debug.LogError($"[GeneratorPuzzleUI] Tìm thấy {foundCells}/{puzzle.TotalCells} ô. Kiểm tra tên Cell_x_y và ma trận GeneratorPuzzle.");
                return;
            }

            closeButton.onClick.RemoveListener(CloseFromButton);
            closeButton.onClick.AddListener(CloseFromButton);

            puzzle.OnPathChanged -= RefreshVisuals;
            puzzle.OnPathChanged += RefreshVisuals;

            popupRoot.SetActive(false);
            isReady = true;
            RefreshVisuals();
            Debug.Log("[GeneratorPuzzleUI] MiniQuest3 UI đã liên kết thành công với Scene.");
        }

        private static Transform FindDescendant(Transform parent, string objectName)
        {
            if (parent == null)
                return null;

            if (parent.name == objectName)
                return parent;

            for (int i = 0; i < parent.childCount; i++)
            {
                Transform found = FindDescendant(parent.GetChild(i), objectName);
                if (found != null)
                    return found;
            }

            return null;
        }

        public void OpenPuzzle(Action solvedCallback)
        {
            if (!isReady || isOpen)
            {
                if (!isReady)
                    Debug.LogError("[GeneratorPuzzleUI] UI chưa sẵn sàng, không thể mở MiniQuest3.");
                return;
            }

            onSolved = solvedCallback;
            completionTimer = -1f;
            isDragging = false;

            previousCursorLock = Cursor.lockState;
            previousCursorVisible = Cursor.visible;
            previousTimeScale = Time.timeScale;

            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            Time.timeScale = 0f;

            popupRoot.SetActive(true);
            isOpen = true;
            puzzle.ResetPuzzle();
            SetStatus("Dẫn điện qua toàn bộ các ô", Color.white);
            RefreshVisuals();
        }

        public void ClosePuzzle()
        {
            if (!isOpen)
                return;

            isOpen = false;
            isDragging = false;
            if (popupRoot != null)
                popupRoot.SetActive(false);

            Cursor.lockState = previousCursorLock;
            Cursor.visible = previousCursorVisible;
            Time.timeScale = previousTimeScale;
            onSolved = null;
        }

        private void CloseFromButton()
        {
            ClosePuzzle();
        }

        private void Update()
        {
            if (!isOpen)
                return;

            if (KeyboardEscapePressed())
            {
                ClosePuzzle();
                return;
            }

            if (puzzle != null && puzzle.IsCompleted)
            {
                if (completionTimer < 0f)
                {
                    completionTimer = Time.unscaledTime;
                    SetStatus("ĐÃ KHÔI PHỤC NGUỒN ĐIỆN!", new Color32(124, 230, 138, 255));
                }

                if (Time.unscaledTime - completionTimer >= completionDelay)
                {
                    Action callback = onSolved;
                    ClosePuzzle();
                    callback?.Invoke();
                }
            }
        }

        private bool KeyboardEscapePressed()
        {
#if ENABLE_INPUT_SYSTEM
            if (UnityEngine.InputSystem.Keyboard.current != null && UnityEngine.InputSystem.Keyboard.current.escapeKey.wasPressedThisFrame)
                return true;
#endif
#if ENABLE_LEGACY_INPUT_MANAGER
            if (Input.GetKeyDown(KeyCode.Escape))
                return true;
#endif
            return false;
        }

        internal void HandleCellPointerDown(int x, int y, PointerEventData.InputButton button)
        {
            if (!isOpen || puzzle == null || puzzle.IsCompleted || button != PointerEventData.InputButton.Left)
                return;

            if (puzzle.Path.Count > 0 && puzzle.Path[puzzle.Path.Count - 1] == new Vector2Int(x, y))
                isDragging = true;
        }

        internal void HandleCellPointerEnter(int x, int y)
        {
            if (!isOpen || !isDragging || puzzle == null || puzzle.IsCompleted)
                return;

            bool moved = puzzle.TryMove(new Vector2Int(x, y));
            if (moved)
            {
                SetStatus("Dẫn điện qua toàn bộ các ô", Color.white);
                UpdateProgress();
            }
        }

        internal void HandleCellPointerUp(PointerEventData.InputButton button)
        {
            if (button == PointerEventData.InputButton.Left)
                isDragging = false;
        }

        private void RefreshVisuals()
        {
            if (puzzle == null)
                return;

            UpdateProgress();
            for (int y = 0; y < GridSize; y++)
            {
                for (int x = 0; x < GridSize; x++)
                {
                    CellVisual visual = cells[x, y];
                    if (visual == null)
                        continue;

                    Vector2Int pos = new Vector2Int(x, y);
                    bool visited = puzzle.IsVisited(pos);
                    visual.background.color = visited ? visitedCellColor : cellColor;

                    // GeneratorPuzzle coordinates use row indices (y increases downward).
                    // Unity UI's local Y increases upward, so invert only the visual
                    // up/down lookup. TryMove and all puzzle rules remain unchanged.
                    bool hasUp = IsPathNeighbor(pos, Vector2Int.down);
                    bool hasDown = IsPathNeighbor(pos, Vector2Int.up);
                    bool hasLeft = IsPathNeighbor(pos, Vector2Int.left);
                    bool hasRight = IsPathNeighbor(pos, Vector2Int.right);

                    visual.up.enabled = hasUp;
                    visual.down.enabled = hasDown;
                    visual.left.enabled = hasLeft;
                    visual.right.enabled = hasRight;
                    visual.center.enabled = visited && (hasUp || hasDown || hasLeft || hasRight);

                    bool isStart = pos == puzzle.StartCell;
                    visual.startOuter.enabled = isStart && showStartOuter;
                    visual.startRing.enabled = isStart && showStartRing;
                    visual.startCore.enabled = isStart && showStartCore;
                }
            }
        }

        private bool IsPathNeighbor(Vector2Int cell, Vector2Int direction)
        {
            IReadOnlyList<Vector2Int> path = puzzle.Path;
            for (int i = 0; i < path.Count; i++)
            {
                if (path[i] != cell)
                    continue;
                if (i > 0 && path[i - 1] == cell + direction)
                    return true;
                if (i < path.Count - 1 && path[i + 1] == cell + direction)
                    return true;
            }
            return false;
        }

        private void UpdateProgress()
        {
            if (progressText != null && puzzle != null)
                progressText.text = $"Đã nối thông: {puzzle.VisitedCells}/{puzzle.TotalCells} mạch";
        }

        private void SetStatus(string message, Color color)
        {
            if (statusText == null)
                return;
            statusText.text = message;
            statusText.color = color;
        }

        private CellVisual BuildCellVisual(Transform cellTransform, Image bg)
        {
            RectTransform rt = cellTransform as RectTransform;
            float size = rt != null ? Mathf.Min(rt.rect.width, rt.rect.height) : 63f;
            float half = size * 0.5f;
            float thickness = Mathf.Min(wireThickness, size * 0.28f);

            bg.sprite = roundedCellSprite;
            bg.type = Image.Type.Simple;
            bg.color = cellColor;

            Image up = CreateImage(cellTransform, "WireUp", new Vector2(0f, half * 0.5f), new Vector2(thickness, half + 2f), roundedWireSprite);
            Image down = CreateImage(cellTransform, "WireDown", new Vector2(0f, -half * 0.5f), new Vector2(thickness, half + 2f), roundedWireSprite);
            Image left = CreateImage(cellTransform, "WireLeft", new Vector2(-half * 0.5f, 0f), new Vector2(half + 2f, thickness), roundedWireSprite);
            Image right = CreateImage(cellTransform, "WireRight", new Vector2(half * 0.5f, 0f), new Vector2(half + 2f, thickness), roundedWireSprite);
            Image center = CreateImage(cellTransform, "WireCenter", Vector2.zero, new Vector2(thickness, thickness), solidCircleSprite);
            Image outer = CreateImage(cellTransform, "StartOuter", Vector2.zero, new Vector2(size * 0.76f, size * 0.76f), solidCircleSprite);
            Image ring = CreateImage(cellTransform, "StartRing", Vector2.zero, new Vector2(size * 0.68f, size * 0.68f), ringCircleSprite);
            Image core = CreateImage(cellTransform, "StartCore", Vector2.zero, new Vector2(size * 0.23f, size * 0.23f), solidCircleSprite);

            foreach (Image img in new[] { up, down, left, right, center, outer, ring, core })
                img.color = wireColor;

            outer.color = new Color32(255, 43, 43, 255);
            ring.color = new Color32(255, 43, 43, 255);
            core.color = new Color32(255, 43, 43, 255);

            return new CellVisual
            {
                background = bg,
                up = up,
                down = down,
                left = left,
                right = right,
                center = center,
                startOuter = outer,
                startRing = ring,
                startCore = core
            };
        }

        private static Image CreateImage(Transform parent, string objectName, Vector2 position, Vector2 size, Sprite sprite)
        {
            Transform existing = parent.Find(objectName);
            Image image = existing != null ? existing.GetComponent<Image>() : null;
            if (image == null)
            {
                GameObject go = new GameObject(objectName, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
                go.transform.SetParent(parent, false);
                image = go.GetComponent<Image>();
            }

            RectTransform rt = image.rectTransform;
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = position;
            rt.sizeDelta = size;
            image.sprite = sprite;
            image.type = Image.Type.Simple;
            image.raycastTarget = false;
            image.enabled = false;
            image.transform.SetAsLastSibling();
            return image;
        }

        private static void EnsureSprites()
        {
            if (roundedCellSprite != null)
                return;
            roundedCellSprite = CreateRoundedRectSprite(64, 64, 9);
            roundedWireSprite = CreateRoundedRectSprite(64, 32, 15);
            solidCircleSprite = CreateCircleSprite(64, false);
            ringCircleSprite = CreateCircleSprite(64, true);
        }

        private static Sprite CreateRoundedRectSprite(int width, int height, int radius)
        {
            Texture2D texture = new Texture2D(width, height, TextureFormat.RGBA32, false);
            texture.name = "GeneratorPuzzleRounded_Runtime";
            texture.wrapMode = TextureWrapMode.Clamp;
            texture.filterMode = FilterMode.Bilinear;
            Color32[] pixels = new Color32[width * height];
            for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                float cx = Mathf.Clamp(x, radius, width - 1 - radius);
                float cy = Mathf.Clamp(y, radius, height - 1 - radius);
                float dx = x - cx;
                float dy = y - cy;
                bool inside = dx * dx + dy * dy <= radius * radius;
                pixels[y * width + x] = inside ? new Color32(255, 255, 255, 255) : new Color32(255, 255, 255, 0);
            }
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            return Sprite.Create(texture, new Rect(0, 0, width, height), new Vector2(0.5f, 0.5f), 100f);
        }

        private static Sprite CreateCircleSprite(int size, bool ring)
        {
            Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            texture.name = ring ? "GeneratorPuzzleRing_Runtime" : "GeneratorPuzzleCircle_Runtime";
            texture.wrapMode = TextureWrapMode.Clamp;
            texture.filterMode = FilterMode.Bilinear;
            Color32[] pixels = new Color32[size * size];
            float center = (size - 1) * 0.5f;
            float outerRadius = size * 0.48f;
            float innerRadius = size * 0.34f;
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float dx = x - center;
                float dy = y - center;
                float distance = Mathf.Sqrt(dx * dx + dy * dy);
                bool inside = distance <= outerRadius && (!ring || distance >= innerRadius);
                pixels[y * size + x] = inside ? new Color32(255, 255, 255, 255) : new Color32(255, 255, 255, 0);
            }
            texture.SetPixels32(pixels);
            texture.Apply(false, true);
            return Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
        }

        private void OnDisable()
        {
            if (isOpen)
                ClosePuzzle();
        }

        private void OnDestroy()
        {
            if (puzzle != null)
                puzzle.OnPathChanged -= RefreshVisuals;
        }
    }

    internal sealed class GeneratorCellPointer : MonoBehaviour, IPointerDownHandler, IPointerEnterHandler, IPointerUpHandler
    {
        private GeneratorPuzzleUI owner;
        private int x;
        private int y;

        public void Bind(GeneratorPuzzleUI puzzleOwner, int cellX, int cellY)
        {
            owner = puzzleOwner;
            x = cellX;
            y = cellY;
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            if (owner != null)
                owner.HandleCellPointerDown(x, y, eventData.button);
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            if (owner != null)
                owner.HandleCellPointerEnter(x, y);
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            if (owner != null)
                owner.HandleCellPointerUp(eventData.button);
        }
    }
}
