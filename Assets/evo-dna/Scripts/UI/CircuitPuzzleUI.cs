using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using TMPro;
using EvoDNA.Systems;

namespace EvoDNA.UI
{
    /// <summary>
    /// Minigame giải đố Nối Mạch Điện theo màu (Flow-Connect 5x5):
    /// - Kéo chuột từ cực màu sáng qua các ô kề nhau sang cực cùng màu mà không cắt đứt dây màu khác.
    /// - Nếu kéo bị kẹt/tắc -> bấm CHƠI LẠI (hoặc ĐỔI BẢNG) để nối lại từ đầu.
    /// - Nối thông tất cả cặp màu -> kích hoạt thành công Cửa Điện!
    /// </summary>
    public class CircuitPuzzleUI : MonoBehaviour
    {
        public static bool IsPuzzleOpen { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            IsPuzzleOpen = false;
        }

        private const int GridSize = 5;

        private struct ColorPairDef
        {
            public Vector2Int start;
            public Vector2Int end;
            public Color color;
            public string colorName;
        }

        private struct PuzzleBoardDef
        {
            public string boardName;
            public ColorPairDef[] pairs;
        }

        // 3 bảng mạch 5x5 đã kiểm chứng 100% giải được (không chồng chéo)
        private static readonly PuzzleBoardDef[] Boards =
        {
            // Bảng 1: Bố cục 3 cặp màu chuẩn sci-fi (Đỏ cam, Xanh lá, Xanh dương)
            new PuzzleBoardDef
            {
                boardName = "Mạch Cửa Điện #01 (3 Cặp Dây)",
                pairs = new[]
                {
                    new ColorPairDef { start = new Vector2Int(0, 2), end = new Vector2Int(3, 2), color = new Color32(0xFF, 0x2B, 0x2B, 0xFF), colorName = "Đỏ" },
                    new ColorPairDef { start = new Vector2Int(1, 1), end = new Vector2Int(4, 4), color = new Color32(0x7C, 0xE6, 0x8A, 0xFF), colorName = "Xanh lá" },
                    new ColorPairDef { start = new Vector2Int(3, 0), end = new Vector2Int(2, 3), color = new Color32(0x50, 0x84, 0xFF, 0xFF), colorName = "Xanh dương" }
                }
            },
            // Bảng 2: 4 cặp màu kín 25 ô (Đỏ, Xanh lá, Xanh dương, Vàng)
            new PuzzleBoardDef
            {
                boardName = "Mạch Cửa Điện #02 (4 Cặp Dây)",
                pairs = new[]
                {
                    new ColorPairDef { start = new Vector2Int(0, 0), end = new Vector2Int(2, 2), color = new Color32(0xFF, 0x2B, 0x2B, 0xFF), colorName = "Đỏ" },
                    new ColorPairDef { start = new Vector2Int(1, 1), end = new Vector2Int(2, 3), color = new Color32(0x7C, 0xE6, 0x8A, 0xFF), colorName = "Xanh lá" },
                    new ColorPairDef { start = new Vector2Int(3, 0), end = new Vector2Int(4, 4), color = new Color32(0x50, 0x84, 0xFF, 0xFF), colorName = "Xanh dương" },
                    new ColorPairDef { start = new Vector2Int(0, 1), end = new Vector2Int(3, 1), color = new Color32(0xFF, 0xED, 0x50, 0xFF), colorName = "Vàng" }
                }
            },
            // Bảng 3: 4 cặp màu vòng cung (Xanh lá, Xanh dương, Đỏ, Vàng)
            new PuzzleBoardDef
            {
                boardName = "Mạch Cửa Điện #03 (4 Cặp Dây)",
                pairs = new[]
                {
                    new ColorPairDef { start = new Vector2Int(0, 3), end = new Vector2Int(2, 2), color = new Color32(0x7C, 0xE6, 0x8A, 0xFF), colorName = "Xanh lá" },
                    new ColorPairDef { start = new Vector2Int(1, 1), end = new Vector2Int(2, 3), color = new Color32(0x50, 0x84, 0xFF, 0xFF), colorName = "Xanh dương" },
                    new ColorPairDef { start = new Vector2Int(4, 0), end = new Vector2Int(3, 3), color = new Color32(0xFF, 0x2B, 0x2B, 0xFF), colorName = "Đỏ" },
                    new ColorPairDef { start = new Vector2Int(0, 4), end = new Vector2Int(4, 1), color = new Color32(0xFF, 0xED, 0x50, 0xFF), colorName = "Vàng" }
                }
            }
        };

        private class CellVisual
        {
            public Image bgImage;
            public Image cellBorder;
            public Image wireUp;
            public Image wireDown;
            public Image wireLeft;
            public Image wireRight;
            public Image centerDot;
            public Image terminalOuter;
            public Image terminalRing;
            public Image terminalCore;
        }

        // Sprite giao diện được tạo một lần khi chạy: không cần thêm asset hoặc sửa hierarchy Scene.
        private static Sprite roundedCellSprite;
        private static Sprite cellBorderSprite;
        private static Sprite roundedWireSprite;
        private static Sprite solidCircleSprite;
        private static Sprite ringCircleSprite;

        // Giao diện được dựng sẵn trong Scene: MiniQuest2Canvas/MiniQuest2Root.
        // Script chỉ liên kết các object này, không tạo popup hoặc lưới mới.
        private GameObject popupRoot;
        private TMP_Text statusText;
        private TMP_Text progressText;
        private Button resetButton;
        private Button nextBoardButton;
        private Button closeButton;
        private readonly CellVisual[,] cells = new CellVisual[GridSize, GridSize];

        private int currentBoardIndex;
        private readonly int[,] terminalColorGrid = new int[GridSize, GridSize]; // -1 = none
        private readonly int[,] occupiedColorGrid = new int[GridSize, GridSize]; // -1 = empty
        private readonly List<List<Vector2Int>> paths = new List<List<Vector2Int>>(4);

        private int activeDragColor = -1;
        private bool isSolved;
        private float solveCloseTimer;

        private Action onSolvedCallback;
        private Action onClosedCallback;

        public void Initialize()
        {
            // Tìm đúng root đã tạo trong Scene. Không tạo UI bằng code.
            Transform canvas = GameObject.Find("MiniQuest2Canvas")?.transform;
            if (canvas == null)
            {
                Debug.LogError("[CircuitPuzzleUI] Không tìm thấy MiniQuest2Canvas trong Scene.");
                return;
            }

            popupRoot = canvas.Find("MiniQuest2Root")?.gameObject;
            if (popupRoot == null)
            {
                Debug.LogError("[CircuitPuzzleUI] Không tìm thấy MiniQuest2Root bên trong MiniQuest2Canvas.");
                return;
            }

            Transform panel = popupRoot.transform.Find("PuzzlePanel");
            if (panel == null)
            {
                Debug.LogError("[CircuitPuzzleUI] Không tìm thấy PuzzlePanel trong MiniQuest2Root.");
                return;
            }

            Transform grid = panel.Find("PuzzleGrid");
            if (grid == null)
            {
                Debug.LogError("[CircuitPuzzleUI] Không tìm thấy PuzzleGrid trong PuzzlePanel.");
                return;
            }

            progressText = panel.Find("ProgressText")?.GetComponent<TMP_Text>();
            statusText = panel.Find("StatusText")?.GetComponent<TMP_Text>();
            resetButton = panel.Find("ResetButton")?.GetComponent<Button>();
            nextBoardButton = panel.Find("NextBoardButton")?.GetComponent<Button>();
            closeButton = panel.Find("CloseButton")?.GetComponent<Button>();

            if (progressText == null || statusText == null || resetButton == null || nextBoardButton == null || closeButton == null)
            {
                Debug.LogError("[CircuitPuzzleUI] Thiếu TMP_Text hoặc Button. Kiểm tra ProgressText, StatusText, ResetButton, NextBoardButton, CloseButton.");
                return;
            }

            // Lấy 25 ô theo tên Cell_01 ... Cell_25; tọa độ logic x/y được ánh xạ theo thứ tự GridLayoutGroup.
            for (int y = 0; y < GridSize; y++)
            {
                for (int x = 0; x < GridSize; x++)
                {
                    int number = y * GridSize + x + 1;
                    Transform cellTransform = grid.Find($"Cell_{number:00}");
                    if (cellTransform == null)
                    {
                        Debug.LogError($"[CircuitPuzzleUI] Không tìm thấy Cell_{number:00} trong PuzzleGrid.");
                        return;
                    }

                    Image bg = cellTransform.GetComponent<Image>();
                    if (bg == null)
                    {
                        Debug.LogError($"[CircuitPuzzleUI] Cell_{number:00} chưa có Image component.");
                        return;
                    }
                    bg.raycastTarget = true;

                    CircuitCellPointer pointer = cellTransform.GetComponent<CircuitCellPointer>();
                    if (pointer == null) pointer = cellTransform.gameObject.AddComponent<CircuitCellPointer>();
                    pointer.Bind(this, x, y);

                    cells[x, y] = BuildCellVisual(cellTransform, bg);
                }
            }

            resetButton.onClick.RemoveListener(ResetCurrentBoard);
            resetButton.onClick.AddListener(ResetCurrentBoard);
            nextBoardButton.onClick.RemoveListener(SwitchNextBoard);
            nextBoardButton.onClick.AddListener(SwitchNextBoard);
            closeButton.onClick.RemoveListener(CloseFromButton);
            closeButton.onClick.AddListener(CloseFromButton);

            EnsureVisualSprites();
            popupRoot.SetActive(false);
        }

        private void CloseFromButton()
        {
            Close(invokeClosedCallback: true);
        }

        public bool IsReady => popupRoot != null && progressText != null && statusText != null;

        public void Open(string doorTitle, Action onSolved, Action onClosed)
        {
            if (!IsReady)
            {
                Debug.LogError("[CircuitPuzzleUI] UI MiniQuest 2 chưa được liên kết đầy đủ trong Scene.");
                return;
            }

            onSolvedCallback = onSolved;
            onClosedCallback = onClosed;
            isSolved = false;
            solveCloseTimer = 0f;
            activeDragColor = -1;

            LoadBoard(currentBoardIndex);
            if (!string.IsNullOrWhiteSpace(doorTitle))
            {
                SetStatus($"{doorTitle} — Giữ chuột trái kéo nối các cực cùng màu.", new Color(0.82f, 0.90f, 0.98f, 1f));
            }
            popupRoot.SetActive(true);
            IsPuzzleOpen = true;
        }

        public void Close(bool invokeClosedCallback = true)
        {
            activeDragColor = -1;
            isSolved = false;
            if (popupRoot != null)
            {
                popupRoot.SetActive(false);
            }
            IsPuzzleOpen = false;

            if (invokeClosedCallback)
            {
                Action cb = onClosedCallback;
                onClosedCallback = null;
                onSolvedCallback = null;
                cb?.Invoke();
            }
        }

        private void Update()
        {
            if (!IsPuzzleOpen) return;

            // Nhả chuột ở bất kỳ đâu sẽ dừng kéo dây
            if (activeDragColor >= 0 && Mouse.current != null && !Mouse.current.leftButton.isPressed)
            {
                activeDragColor = -1;
                CheckDeadlockHint();
            }

            // Phím ESC đóng bảng giải đố, phím R chơi lại nhanh
            Keyboard kb = Keyboard.current;
            if (kb != null && !isSolved)
            {
                if (kb.escapeKey.wasPressedThisFrame)
                {
                    GameFlowManager.ConsumeEscapeThisFrame();
                    Close(invokeClosedCallback: true);
                    return;
                }
                if (kb.rKey.wasPressedThisFrame)
                {
                    ResetCurrentBoard();
                    return;
                }
            }

            if (isSolved)
            {
                solveCloseTimer -= Time.unscaledDeltaTime;
                if (solveCloseTimer <= 0f)
                {
                    Action solvedCb = onSolvedCallback;
                    onSolvedCallback = null;
                    onClosedCallback = null;
                    Close(invokeClosedCallback: false);
                    solvedCb?.Invoke();
                }
            }
        }

        private void LoadBoard(int boardIdx)
        {
            currentBoardIndex = ((boardIdx % Boards.Length) + Boards.Length) % Boards.Length;
            PuzzleBoardDef def = Boards[currentBoardIndex];

            paths.Clear();
            for (int i = 0; i < def.pairs.Length; i++)
            {
                paths.Add(new List<Vector2Int>(16));
            }

            ClearGridOccupancy();

            for (int y = 0; y < GridSize; y++)
            {
                for (int x = 0; x < GridSize; x++)
                {
                    terminalColorGrid[x, y] = -1;
                }
            }

            for (int i = 0; i < def.pairs.Length; i++)
            {
                Vector2Int s = def.pairs[i].start;
                Vector2Int e = def.pairs[i].end;
                terminalColorGrid[s.x, s.y] = i;
                terminalColorGrid[e.x, e.y] = i;
                occupiedColorGrid[s.x, s.y] = i;
                occupiedColorGrid[e.x, e.y] = i;
            }

            activeDragColor = -1;
            isSolved = false;
            SetStatus($"{def.boardName} — Giữ chuột trái kéo nối các cực CÙNG MÀU (không cắt nhau).", new Color(0.82f, 0.90f, 0.98f, 1f));
            RefreshAllVisuals();
        }

        private void ResetCurrentBoard()
        {
            if (isSolved) return;
            LoadBoard(currentBoardIndex);
            SetStatus("Đã xóa toàn bộ dây! Hãy thử nối lại từ đầu.", new Color(1.0f, 0.85f, 0.35f, 1f));
        }

        private void SwitchNextBoard()
        {
            if (isSolved) return;
            LoadBoard(currentBoardIndex + 1);
            SetStatus("Đã chuyển sang bảng mạch khác! Giữ chuột kéo nối các cực cùng màu.", new Color(0.65f, 0.92f, 1f, 1f));
        }

        private void ClearGridOccupancy()
        {
            for (int y = 0; y < GridSize; y++)
            {
                for (int x = 0; x < GridSize; x++)
                {
                    occupiedColorGrid[x, y] = -1;
                }
            }
        }

        private void RebuildOccupancyFromPaths()
        {
            ClearGridOccupancy();
            PuzzleBoardDef def = Boards[currentBoardIndex];
            for (int c = 0; c < def.pairs.Length; c++)
            {
                occupiedColorGrid[def.pairs[c].start.x, def.pairs[c].start.y] = c;
                occupiedColorGrid[def.pairs[c].end.x, def.pairs[c].end.y] = c;

                List<Vector2Int> p = paths[c];
                for (int i = 0; i < p.Count; i++)
                {
                    occupiedColorGrid[p[i].x, p[i].y] = c;
                }
            }
        }

        internal void HandleCellPointerDown(int x, int y)
        {
            if (!IsPuzzleOpen || isSolved) return;

            Vector2Int cell = new Vector2Int(x, y);
            int termColor = terminalColorGrid[x, y];

            // 1. Bấm trực tiếp vào cực màu -> Bắt đầu vẽ mới dây của màu đó
            if (termColor >= 0)
            {
                paths[termColor].Clear();
                paths[termColor].Add(cell);
                activeDragColor = termColor;
                RebuildOccupancyFromPaths();
                RefreshAllVisuals();
                return;
            }

            // 2. Bấm vào 1 đoạn dây đang có -> Cắt ngắn dây về đúng ô đó để kéo tiếp
            int occColor = occupiedColorGrid[x, y];
            if (occColor >= 0)
            {
                List<Vector2Int> p = paths[occColor];
                int idx = p.IndexOf(cell);
                if (idx >= 0)
                {
                    p.RemoveRange(idx + 1, p.Count - (idx + 1));
                    activeDragColor = occColor;
                    RebuildOccupancyFromPaths();
                    RefreshAllVisuals();
                }
            }
        }

        internal void HandleCellPointerEnter(int x, int y)
        {
            if (!IsPuzzleOpen || isSolved || activeDragColor < 0) return;

            List<Vector2Int> p = paths[activeDragColor];
            if (p.Count == 0) return;

            Vector2Int head = p[p.Count - 1];
            Vector2Int next = new Vector2Int(x, y);
            if (head == next) return;

            // Chỉ cho phép đi sang ô kề ngang/dọc (Manhattan distance == 1)
            int dist = Mathf.Abs(head.x - next.x) + Mathf.Abs(head.y - next.y);
            if (dist != 1) return;

            // Nếu dây màu này đã nối xong 2 đầu mà không phải kéo lùi -> dừng không kéo lố qua cực đích
            if (IsColorCompleted(activeDragColor))
            {
                if (p.Count >= 2 && p[p.Count - 2] == next)
                {
                    p.RemoveAt(p.Count - 1);
                    RebuildOccupancyFromPaths();
                    RefreshAllVisuals();
                }
                return;
            }

            // Kéo lùi về ô trước đó trong chính dây đang vẽ -> tự thu dây lại mượt mà
            int existingIdx = p.IndexOf(next);
            if (existingIdx >= 0)
            {
                p.RemoveRange(existingIdx + 1, p.Count - (existingIdx + 1));
                RebuildOccupancyFromPaths();
                RefreshAllVisuals();
                return;
            }

            // Không được đi vào cực màu khác
            int termColor = terminalColorGrid[x, y];
            if (termColor >= 0 && termColor != activeDragColor)
            {
                SetStatus("Không thể nối vào cực khác màu!", new Color(1f, 0.45f, 0.40f, 1f));
                return;
            }

            // Không được cắt ngang dây màu khác
            int occColor = occupiedColorGrid[x, y];
            if (occColor >= 0 && occColor != activeDragColor)
            {
                SetStatus("Dây không được cắt ngang mạch màu khác! Kéo đường vòng hoặc bấm CHƠI LẠI.", new Color(1f, 0.65f, 0.30f, 1f));
                return;
            }

            // Ô hợp lệ -> nối dây vào ô tiếp theo!
            p.Add(next);
            RebuildOccupancyFromPaths();
            RefreshAllVisuals();

            // Kiểm tra đã chạm cực đích cùng màu chưa
            if (termColor == activeDragColor && p.Count >= 2)
            {
                string colName = Boards[currentBoardIndex].pairs[activeDragColor].colorName;
                activeDragColor = -1;

                if (CheckAllCompleted())
                {
                    isSolved = true;
                    solveCloseTimer = 0.75f;
                    SetStatus("KẾT NỐI MẠCH THÀNH CÔNG! Đang cấp điện mở khóa Cửa Điện...", new Color(0.32f, 1.0f, 0.50f, 1f));
                    RefreshAllVisuals();
                }
                else
                {
                    SetStatus($"Đã nối thông mạch màu {colName}! Tiếp tục nối các màu còn lại.", new Color(0.60f, 0.96f, 0.65f, 1f));
                    CheckDeadlockHint();
                }
            }
        }

        internal void HandleCellPointerUp()
        {
            if (activeDragColor >= 0)
            {
                activeDragColor = -1;
                CheckDeadlockHint();
            }
        }

        private bool IsColorCompleted(int colorIdx)
        {
            PuzzleBoardDef def = Boards[currentBoardIndex];
            if (colorIdx < 0 || colorIdx >= def.pairs.Length) return false;
            List<Vector2Int> p = paths[colorIdx];
            if (p.Count < 2) return false;

            Vector2Int first = p[0];
            Vector2Int last = p[p.Count - 1];
            Vector2Int s = def.pairs[colorIdx].start;
            Vector2Int e = def.pairs[colorIdx].end;
            return (first == s && last == e) || (first == e && last == s);
        }

        private bool CheckAllCompleted()
        {
            PuzzleBoardDef def = Boards[currentBoardIndex];
            for (int i = 0; i < def.pairs.Length; i++)
            {
                if (!IsColorCompleted(i)) return false;
            }
            return true;
        }

        /// <summary>
        /// Kiểm tra xem còn cặp màu nào bị dây khác chắn kín hoàn toàn (không còn đường nối) hay không -> gợi ý Chơi Lại.
        /// </summary>
        private void CheckDeadlockHint()
        {
            if (isSolved) return;

            PuzzleBoardDef def = Boards[currentBoardIndex];
            for (int i = 0; i < def.pairs.Length; i++)
            {
                if (IsColorCompleted(i)) continue;
                if (!CanReachPair(i, def.pairs[i].start, def.pairs[i].end))
                {
                    SetStatus($"Đường nối màu {def.pairs[i].colorName} đang bị chặn kín! Hãy kéo lại dây hoặc bấm [CHƠI LẠI].", new Color(1.0f, 0.52f, 0.35f, 1f));
                    return;
                }
            }
        }

        private bool CanReachPair(int colorIdx, Vector2Int start, Vector2Int goal)
        {
            bool[,] visited = new bool[GridSize, GridSize];
            Queue<Vector2Int> q = new Queue<Vector2Int>(25);
            q.Enqueue(start);
            visited[start.x, start.y] = true;

            int[] dx = { 1, -1, 0, 0 };
            int[] dy = { 0, 0, 1, -1 };

            while (q.Count > 0)
            {
                Vector2Int cur = q.Dequeue();
                if (cur == goal) return true;

                for (int d = 0; d < 4; d++)
                {
                    int nx = cur.x + dx[d];
                    int ny = cur.y + dy[d];
                    if (nx < 0 || nx >= GridSize || ny < 0 || ny >= GridSize) continue;
                    if (visited[nx, ny]) continue;

                    int occ = occupiedColorGrid[nx, ny];
                    int term = terminalColorGrid[nx, ny];
                    bool passable = (nx == goal.x && ny == goal.y) ||
                                    (term == -1 && (occ == -1 || occ == colorIdx));
                    if (!passable) continue;

                    visited[nx, ny] = true;
                    q.Enqueue(new Vector2Int(nx, ny));
                }
            }

            return false;
        }

        private void RefreshAllVisuals()
        {
            PuzzleBoardDef def = Boards[currentBoardIndex];

            // 1. Reset hình ảnh toàn bộ 25 ô
            for (int y = 0; y < GridSize; y++)
            {
                for (int x = 0; x < GridSize; x++)
                {
                    CellVisual cv = cells[x, y];
                    cv.bgImage.color = new Color(0.025f, 0.035f, 0.045f, 0.98f);
                    cv.cellBorder.color = new Color(0.19f, 0.21f, 0.23f, 0.95f);
                    cv.cellBorder.enabled = true;
                    cv.wireUp.enabled = false;
                    cv.wireDown.enabled = false;
                    cv.wireLeft.enabled = false;
                    cv.wireRight.enabled = false;
                    cv.centerDot.enabled = false;
                    cv.terminalOuter.enabled = false;
                    cv.terminalRing.enabled = false;
                    cv.terminalCore.enabled = false;
                }
            }

            // 2. Vẽ dây nối phát sáng cho từng màu
            int solvedPairs = 0;
            for (int c = 0; c < def.pairs.Length; c++)
            {
                Color wireCol = def.pairs[c].color;
                bool done = IsColorCompleted(c);
                if (done) solvedPairs++;

                Color bgTint = new Color(wireCol.r, wireCol.g, wireCol.b, 0.5f);
                Color brightWire = done
                    ? Color.Lerp(wireCol, Color.white, 0.28f)
                    : wireCol;

                List<Vector2Int> p = paths[c];
                for (int i = 0; i < p.Count; i++)
                {
                    Vector2Int cur = p[i];
                    CellVisual cv = cells[cur.x, cur.y];
                    cv.bgImage.color = bgTint;

                    if (p.Count > 1)
                    {
                        cv.centerDot.enabled = true;
                        cv.centerDot.color = Color.Lerp(brightWire, Color.white, 0.45f);
                    }

                    if (i > 0) EnableArm(cv, cur, p[i - 1], brightWire);
                    if (i + 1 < p.Count) EnableArm(cv, cur, p[i + 1], brightWire);
                }
            }

            // 3. Vẽ các Cực Màu (Terminals) đè nổi rõ trên cùng
            for (int c = 0; c < def.pairs.Length; c++)
            {
                Color baseCol = def.pairs[c].color;
                bool done = IsColorCompleted(c);
                Color ringCol = done ? Color.Lerp(baseCol, Color.white, 0.22f) : baseCol;

                DrawTerminal(def.pairs[c].start, baseCol, ringCol, done);
                DrawTerminal(def.pairs[c].end, baseCol, ringCol, done);
            }

            if (progressText != null)
            {
                progressText.text = $"ĐÃ NỐI THÔNG: {solvedPairs} / {def.pairs.Length} MẠCH";
                progressText.color = solvedPairs == def.pairs.Length
                    ? new Color(0.35f, 1.0f, 0.52f, 1f)
                    : new Color(0.95f, 0.85f, 0.40f, 1f);
            }
        }

        private void DrawTerminal(Vector2Int pos, Color baseCol, Color ringCol, bool isConnected)
        {
            CellVisual cv = cells[pos.x, pos.y];
            // Không vẽ đĩa đen phía sau vòng tròn: lớp này tạo ra viền đen kép.
            cv.terminalOuter.enabled = false;

            // Chỉ hiển thị vòng tròn màu, phần giữa trong suốt.
            cv.terminalRing.enabled = true;
            cv.terminalRing.color = isConnected
                ? Color.Lerp(baseCol, Color.white, 0.16f)
                : baseCol;
            cv.terminalCore.enabled = false;
        }

        private static void EnableArm(CellVisual cv, Vector2Int from, Vector2Int to, Color color)
        {
            if (to.y < from.y) { cv.wireUp.enabled = true; cv.wireUp.color = color; }
            else if (to.y > from.y) { cv.wireDown.enabled = true; cv.wireDown.color = color; }
            else if (to.x < from.x) { cv.wireLeft.enabled = true; cv.wireLeft.color = color; }
            else if (to.x > from.x) { cv.wireRight.enabled = true; cv.wireRight.color = color; }
        }

        private void SetStatus(string msg, Color color)
        {
            if (statusText != null)
            {
                statusText.text = msg;
                statusText.color = color;
            }
        }

        // Mỗi ô vẫn là object do người dùng tạo trong Scene. Script chỉ gắn sprite và
        // thêm các lớp đồ họa con để tạo giao diện giống mẫu thiết kế.
        private CellVisual BuildCellVisual(Transform cellTransform, Image bg)
        {
            EnsureVisualSprites();
            RectTransform rt = cellTransform as RectTransform;
            float size = rt != null ? Mathf.Min(rt.rect.width, rt.rect.height) : 63f;
            float half = size * 0.5f;
            float wireThickness = Mathf.Max(7f, size * 0.19f);

            bg.sprite = roundedCellSprite;
            bg.type = Image.Type.Simple;
            bg.preserveAspect = false;

            Image border = CreateWireBar(cellTransform, "CellBorder", Vector2.zero, new Vector2(size, size));
            border.sprite = cellBorderSprite;
            border.color = new Color(0.19f, 0.21f, 0.23f, 0.95f);
            border.transform.SetAsLastSibling();

            Image wireUp = CreateWireBar(cellTransform, "WireUp", new Vector2(0f, half * 0.5f), new Vector2(wireThickness, half + 3f));
            Image wireDown = CreateWireBar(cellTransform, "WireDown", new Vector2(0f, -half * 0.5f), new Vector2(wireThickness, half + 3f));
            Image wireLeft = CreateWireBar(cellTransform, "WireLeft", new Vector2(-half * 0.5f, 0f), new Vector2(half + 3f, wireThickness));
            Image wireRight = CreateWireBar(cellTransform, "WireRight", new Vector2(half * 0.5f, 0f), new Vector2(half + 3f, wireThickness));
            Image center = CreateWireBar(cellTransform, "WireCenter", Vector2.zero, new Vector2(wireThickness * 0.92f, wireThickness * 0.92f));
            Image outer = CreateWireBar(cellTransform, "TerminalOuter", Vector2.zero, new Vector2(size * 0.76f, size * 0.76f));
            Image ring = CreateWireBar(cellTransform, "TerminalRing", Vector2.zero, new Vector2(size * 0.68f, size * 0.68f));
            Image core = CreateWireBar(cellTransform, "TerminalCore", Vector2.zero, new Vector2(size * 0.23f, size * 0.23f));

            wireUp.sprite = roundedWireSprite;
            wireDown.sprite = roundedWireSprite;
            wireLeft.sprite = roundedWireSprite;
            wireRight.sprite = roundedWireSprite;
            center.sprite = solidCircleSprite;
            outer.sprite = solidCircleSprite;
            ring.sprite = ringCircleSprite;
            core.sprite = solidCircleSprite;

            return new CellVisual
            {
                bgImage = bg,
                cellBorder = border,
                wireUp = wireUp,
                wireDown = wireDown,
                wireLeft = wireLeft,
                wireRight = wireRight,
                centerDot = center,
                terminalOuter = outer,
                terminalRing = ring,
                terminalCore = core
            };
        }

        private static Image CreateWireBar(Transform parent, string name, Vector2 pos, Vector2 size)
        {
            Transform existing = parent.Find(name);
            Image img;
            if (existing != null)
            {
                img = existing.GetComponent<Image>();
                if (img == null)
                {
                    UnityEngine.Object.Destroy(existing.gameObject);
                    existing = null;
                }
            }
            else img = null;

            if (existing == null)
            {
                GameObject go = new GameObject(name, typeof(RectTransform), typeof(Image));
                go.transform.SetParent(parent, false);
                img = go.GetComponent<Image>();
            }

            RectTransform rt = img.rectTransform;
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;
            img.color = Color.white;
            img.raycastTarget = false;
            img.enabled = false;
            return img;
        }

        private static void EnsureVisualSprites()
        {
            if (roundedCellSprite != null) return;
            roundedCellSprite = CreateRoundedRectSprite(64, 64, 9, false);
            cellBorderSprite = CreateRoundedRectSprite(64, 64, 9, true);
            roundedWireSprite = CreateRoundedRectSprite(64, 32, 15, false);
            solidCircleSprite = CreateCircleSprite(64, false);
            ringCircleSprite = CreateCircleSprite(64, true);
        }

        private static Sprite CreateRoundedRectSprite(int width, int height, int radius, bool borderOnly)
        {
            Texture2D tex = new Texture2D(width, height, TextureFormat.RGBA32, false);
            tex.name = borderOnly ? "CircuitCellBorder_Runtime" : "CircuitRoundedShape_Runtime";
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            Color32[] pixels = new Color32[width * height];
            int inset = borderOnly ? 3 : 0;
            for (int y = 0; y < height; y++)
            {
                for (int x = 0; x < width; x++)
                {
                    bool outer = IsInsideRoundedRect(x, y, width, height, radius);
                    bool inner = borderOnly && IsInsideRoundedRect(x, y, width, height, radius, inset + 1);
                    pixels[y * width + x] = outer && !inner ? new Color32(255, 255, 255, 255) : new Color32(255, 255, 255, 0);
                }
            }
            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            return Sprite.Create(tex, new Rect(0, 0, width, height), new Vector2(0.5f, 0.5f), 100f);
        }

        private static bool IsInsideRoundedRect(int x, int y, int width, int height, int radius, int inset = 0)
        {
            float left = inset, right = width - 1 - inset;
            float bottom = inset, top = height - 1 - inset;
            float r = Mathf.Max(1, radius - inset);
            float cx = Mathf.Clamp(x, left + r, right - r);
            float cy = Mathf.Clamp(y, bottom + r, top - r);
            float dx = x - cx, dy = y - cy;
            return x >= left && x <= right && y >= bottom && y <= top && dx * dx + dy * dy <= r * r;
        }

        private static Sprite CreateCircleSprite(int size, bool ring)
        {
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            tex.name = ring ? "CircuitTerminalRing_Runtime" : "CircuitCircle_Runtime";
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            Color32[] pixels = new Color32[size * size];
            float c = (size - 1) * 0.5f;
            float outerR = size * 0.48f;
            float innerR = size * (ring ? 0.38f : 0f);
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = x - c, dy = y - c;
                    float d2 = dx * dx + dy * dy;
                    bool inside = d2 <= outerR * outerR && (!ring || d2 >= innerR * innerR);
                    pixels[y * size + x] = inside ? new Color32(255, 255, 255, 255) : new Color32(255, 255, 255, 0);
                }
            }
            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            return Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), 100f);
        }

    }

    internal class CircuitCellPointer : MonoBehaviour, IPointerDownHandler, IPointerEnterHandler, IPointerUpHandler
    {
        private CircuitPuzzleUI owner;
        private int gridX;
        private int gridY;

        public void Bind(CircuitPuzzleUI puzzleOwner, int x, int y)
        {
            owner = puzzleOwner;
            gridX = x;
            gridY = y;
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            if (eventData.button == PointerEventData.InputButton.Left && owner != null)
            {
                owner.HandleCellPointerDown(gridX, gridY);
            }
        }

        public void OnPointerEnter(PointerEventData eventData)
        {
            if (owner != null)
            {
                owner.HandleCellPointerEnter(gridX, gridY);
            }
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            if (eventData.button == PointerEventData.InputButton.Left && owner != null)
            {
                owner.HandleCellPointerUp();
            }
        }
    }
}
