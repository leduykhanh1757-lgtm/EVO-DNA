using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;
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
                    new ColorPairDef { start = new Vector2Int(0, 2), end = new Vector2Int(3, 2), color = new Color(1.00f, 0.36f, 0.24f, 1f), colorName = "Đỏ" },
                    new ColorPairDef { start = new Vector2Int(1, 1), end = new Vector2Int(4, 4), color = new Color(0.58f, 0.96f, 0.22f, 1f), colorName = "Xanh lá" },
                    new ColorPairDef { start = new Vector2Int(3, 0), end = new Vector2Int(2, 3), color = new Color(0.18f, 0.78f, 1.00f, 1f), colorName = "Xanh dương" }
                }
            },
            // Bảng 2: 4 cặp màu kín 25 ô (Đỏ, Xanh lá, Xanh dương, Vàng)
            new PuzzleBoardDef
            {
                boardName = "Mạch Cửa Điện #02 (4 Cặp Dây)",
                pairs = new[]
                {
                    new ColorPairDef { start = new Vector2Int(0, 0), end = new Vector2Int(2, 2), color = new Color(1.00f, 0.34f, 0.24f, 1f), colorName = "Đỏ" },
                    new ColorPairDef { start = new Vector2Int(1, 1), end = new Vector2Int(2, 3), color = new Color(0.45f, 0.96f, 0.28f, 1f), colorName = "Xanh lá" },
                    new ColorPairDef { start = new Vector2Int(3, 0), end = new Vector2Int(4, 4), color = new Color(0.18f, 0.78f, 1.00f, 1f), colorName = "Xanh dương" },
                    new ColorPairDef { start = new Vector2Int(0, 1), end = new Vector2Int(3, 1), color = new Color(1.00f, 0.84f, 0.18f, 1f), colorName = "Vàng" }
                }
            },
            // Bảng 3: 4 cặp màu vòng cung (Xanh lá, Xanh dương, Đỏ, Vàng)
            new PuzzleBoardDef
            {
                boardName = "Mạch Cửa Điện #03 (4 Cặp Dây)",
                pairs = new[]
                {
                    new ColorPairDef { start = new Vector2Int(0, 3), end = new Vector2Int(2, 2), color = new Color(0.45f, 0.96f, 0.28f, 1f), colorName = "Xanh lá" },
                    new ColorPairDef { start = new Vector2Int(1, 1), end = new Vector2Int(2, 3), color = new Color(0.18f, 0.78f, 1.00f, 1f), colorName = "Xanh dương" },
                    new ColorPairDef { start = new Vector2Int(4, 0), end = new Vector2Int(3, 3), color = new Color(1.00f, 0.34f, 0.24f, 1f), colorName = "Đỏ" },
                    new ColorPairDef { start = new Vector2Int(0, 4), end = new Vector2Int(4, 1), color = new Color(1.00f, 0.84f, 0.18f, 1f), colorName = "Vàng" }
                }
            }
        };

        private class CellVisual
        {
            public Image bgImage;
            public Image wireUp;
            public Image wireDown;
            public Image wireLeft;
            public Image wireRight;
            public Image centerDot;
            public Image terminalOuter;
            public Image terminalRing;
            public Image terminalCore;
        }

        private GameObject popupRoot;
        private Text titleText;
        private Text statusText;
        private Text progressText;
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

        public void Initialize(Transform canvasParent, Font font)
        {
            BuildUI(canvasParent, font);
            popupRoot.SetActive(false);
        }

        public void Open(string doorTitle, Action onSolved, Action onClosed)
        {
            onSolvedCallback = onSolved;
            onClosedCallback = onClosed;
            isSolved = false;
            solveCloseTimer = 0f;
            activeDragColor = -1;

            if (titleText != null)
            {
                titleText.text = $"GIẢI ĐỐ MẠCH CẦU CHÌ — {doorTitle.ToUpperInvariant()}";
            }

            LoadBoard(currentBoardIndex);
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
                    cv.bgImage.color = new Color(0.06f, 0.08f, 0.11f, 0.96f);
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

                Color bgTint = new Color(wireCol.r * 0.24f, wireCol.g * 0.24f, wireCol.b * 0.24f, 0.92f);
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
            cv.terminalOuter.enabled = true;
            cv.terminalOuter.color = new Color(baseCol.r * 0.38f, baseCol.g * 0.38f, baseCol.b * 0.38f, 1f);

            cv.terminalRing.enabled = true;
            cv.terminalRing.color = ringCol;

            cv.terminalCore.enabled = true;
            cv.terminalCore.color = isConnected
                ? Color.white
                : Color.Lerp(baseCol, Color.white, 0.55f);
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

        // =====================================================================
        // XÂY DỰNG GIAO DIỆN 5x5 SCI-FI PROCEDURAL
        // =====================================================================

        private void BuildUI(Transform canvasParent, Font font)
        {
            // Nền tối che toàn màn hình
            popupRoot = new GameObject("CircuitPuzzlePopup", typeof(RectTransform), typeof(Image));
            popupRoot.transform.SetParent(canvasParent, false);
            RectTransform overlayRt = popupRoot.GetComponent<RectTransform>();
            overlayRt.anchorMin = Vector2.zero;
            overlayRt.anchorMax = Vector2.one;
            overlayRt.offsetMin = Vector2.zero;
            overlayRt.offsetMax = Vector2.zero;
            popupRoot.GetComponent<Image>().color = new Color(0.02f, 0.04f, 0.07f, 0.84f);

            // Hộp chính giữa màn hình
            GameObject box = new GameObject("CircuitBox", typeof(RectTransform), typeof(Image), typeof(Outline));
            box.transform.SetParent(popupRoot.transform, false);
            RectTransform boxRt = box.GetComponent<RectTransform>();
            boxRt.anchorMin = new Vector2(0.5f, 0.5f);
            boxRt.anchorMax = new Vector2(0.5f, 0.5f);
            boxRt.pivot = new Vector2(0.5f, 0.5f);
            boxRt.sizeDelta = new Vector2(560f, 680f);
            box.GetComponent<Image>().color = new Color(0.06f, 0.09f, 0.13f, 0.98f);
            Outline boxOutline = box.GetComponent<Outline>();
            boxOutline.effectColor = new Color(0.20f, 0.72f, 0.96f, 0.55f);
            boxOutline.effectDistance = new Vector2(2f, -2f);

            // Tiêu đề
            titleText = CreateLabel(box.transform, "Title", "GIẢI ĐỐ MẠCH CẦU CHÌ", font, 20, FontStyle.Bold,
                new Color(0.38f, 0.92f, 1f, 1f), new Vector2(0f, 306f), new Vector2(520f, 32f));

            // Tiến độ nối
            progressText = CreateLabel(box.transform, "Progress", "ĐÃ NỐI THÔNG: 0 / 3 MẠCH", font, 16, FontStyle.Bold,
                new Color(0.95f, 0.85f, 0.40f, 1f), new Vector2(0f, 274f), new Vector2(520f, 26f));

            // Trạng thái / hướng dẫn
            statusText = CreateLabel(box.transform, "Status", "Giữ chuột trái kéo nối các cực cùng màu.", font, 14, FontStyle.Normal,
                new Color(0.84f, 0.90f, 0.96f, 1f), new Vector2(0f, 240f), new Vector2(520f, 36f));

            // Khung lưới 5x5 (430 x 430 px)
            GameObject gridFrame = new GameObject("GridFrame", typeof(RectTransform), typeof(Image));
            gridFrame.transform.SetParent(box.transform, false);
            RectTransform gfRt = gridFrame.GetComponent<RectTransform>();
            gfRt.anchorMin = new Vector2(0.5f, 0.5f);
            gfRt.anchorMax = new Vector2(0.5f, 0.5f);
            gfRt.pivot = new Vector2(0.5f, 0.5f);
            gfRt.anchoredPosition = new Vector2(0f, -6f);
            gfRt.sizeDelta = new Vector2(440f, 440f);
            gridFrame.GetComponent<Image>().color = new Color(0.03f, 0.05f, 0.07f, 1f);

            const float cellSize = 84f;
            const float gap = 4f;
            float totalSpan = GridSize * cellSize + (GridSize - 1) * gap;
            float startX = -totalSpan * 0.5f + cellSize * 0.5f;
            float startY = totalSpan * 0.5f - cellSize * 0.5f;

            for (int y = 0; y < GridSize; y++)
            {
                for (int x = 0; x < GridSize; x++)
                {
                    cells[x, y] = BuildCellVisual(gridFrame.transform, x, y,
                        new Vector2(startX + x * (cellSize + gap), startY - y * (cellSize + gap)),
                        cellSize);
                }
            }

            // Thanh nút điều khiển bên dưới (CHƠI LẠI / ĐỔI BẢNG / ĐÓNG)
            CreateActionButton(box.transform, "BtnReset", "CHƠI LẠI [R]", font,
                new Vector2(-165f, -285f), new Vector2(165f, 44f),
                new Color(0.62f, 0.40f, 0.10f, 1f), ResetCurrentBoard);

            CreateActionButton(box.transform, "BtnNextBoard", "ĐỔI BẢNG MẠCH", font,
                new Vector2(8f, -285f), new Vector2(165f, 44f),
                new Color(0.14f, 0.38f, 0.56f, 1f), SwitchNextBoard);

            CreateActionButton(box.transform, "BtnClose", "ĐÓNG [ESC]", font,
                new Vector2(175f, -285f), new Vector2(145f, 44f),
                new Color(0.52f, 0.16f, 0.16f, 1f), () => Close(invokeClosedCallback: true));
        }

        private CellVisual BuildCellVisual(Transform parent, int gx, int gy, Vector2 anchoredPos, float size)
        {
            GameObject cellObj = new GameObject($"Cell_{gx}_{gy}", typeof(RectTransform), typeof(Image));
            cellObj.transform.SetParent(parent, false);
            RectTransform rt = cellObj.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = anchoredPos;
            rt.sizeDelta = new Vector2(size, size);

            Image bg = cellObj.GetComponent<Image>();
            bg.color = new Color(0.06f, 0.08f, 0.11f, 0.96f);
            bg.raycastTarget = true;

            CircuitCellPointer pointer = cellObj.AddComponent<CircuitCellPointer>();
            pointer.Bind(this, gx, gy);

            float wireThickness = 11f;
            float half = size * 0.5f;

            CellVisual cv = new CellVisual
            {
                bgImage = bg,
                wireUp = CreateWireBar(cellObj.transform, "WireUp", new Vector2(0f, half * 0.5f), new Vector2(wireThickness, half + 4f)),
                wireDown = CreateWireBar(cellObj.transform, "WireDown", new Vector2(0f, -half * 0.5f), new Vector2(wireThickness, half + 4f)),
                wireLeft = CreateWireBar(cellObj.transform, "WireLeft", new Vector2(-half * 0.5f, 0f), new Vector2(half + 4f, wireThickness)),
                wireRight = CreateWireBar(cellObj.transform, "WireRight", new Vector2(half * 0.5f, 0f), new Vector2(half + 4f, wireThickness)),
                centerDot = CreateWireBar(cellObj.transform, "CenterDot", Vector2.zero, new Vector2(16f, 16f)),
                terminalOuter = CreateWireBar(cellObj.transform, "TermOuter", Vector2.zero, new Vector2(size * 0.78f, size * 0.78f)),
                terminalRing = CreateWireBar(cellObj.transform, "TermRing", Vector2.zero, new Vector2(size * 0.58f, size * 0.58f)),
                terminalCore = CreateWireBar(cellObj.transform, "TermCore", Vector2.zero, new Vector2(size * 0.24f, size * 0.24f))
            };

            return cv;
        }

        private static Image CreateWireBar(Transform parent, string name, Vector2 pos, Vector2 size)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(Image));
            go.transform.SetParent(parent, false);
            RectTransform rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;

            Image img = go.GetComponent<Image>();
            img.raycastTarget = false;
            img.enabled = false;
            return img;
        }

        private static Text CreateLabel(Transform parent, string name, string content, Font font, int fontSize, FontStyle style, Color color, Vector2 pos, Vector2 size)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(Text));
            go.transform.SetParent(parent, false);
            RectTransform rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;

            Text txt = go.GetComponent<Text>();
            txt.font = font;
            txt.fontSize = fontSize;
            txt.fontStyle = style;
            txt.alignment = TextAnchor.MiddleCenter;
            txt.horizontalOverflow = HorizontalWrapMode.Wrap;
            txt.verticalOverflow = VerticalWrapMode.Overflow;
            txt.color = color;
            txt.text = content;
            txt.raycastTarget = false;
            return txt;
        }

        private static void CreateActionButton(Transform parent, string name, string label, Font font, Vector2 pos, Vector2 size, Color bgColor, Action onClick)
        {
            GameObject go = new GameObject(name, typeof(RectTransform), typeof(Image), typeof(Button));
            go.transform.SetParent(parent, false);
            RectTransform rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, 0.5f);
            rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = pos;
            rt.sizeDelta = size;

            go.GetComponent<Image>().color = bgColor;
            Button btn = go.GetComponent<Button>();
            btn.onClick.AddListener(() => onClick?.Invoke());

            CreateLabel(go.transform, "Label", label, font, 15, FontStyle.Bold, Color.white, Vector2.zero, size);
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
