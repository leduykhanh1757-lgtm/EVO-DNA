
using UnityEngine;
using EvoDNA.Interaction;

namespace EvoDNA.UI
{
    public class GeneratorPuzzleUI : MonoBehaviour
    {
        [Header("Puzzle")]
        [SerializeField] private GeneratorPuzzle puzzle;

        [Header("Appearance")]
        [SerializeField] private float cellSize = 65f;
        [SerializeField] private float cellGap = 7f;
        [SerializeField] private float lineWidth = 16f;

        private readonly Color backgroundColor =
            new Color32(36, 43, 46, 255);

        private readonly Color normalColor =
            new Color32(96, 108, 123, 255);

        private readonly Color visitedColor =
            new Color32(129, 124, 240, 255);

        private readonly Color pathColor =
            new Color32(179, 188, 255, 255);

        private readonly Color progressColor =
            new Color32(230, 165, 44, 255);

        private bool isOpen;
        private bool isDragging;

        // Thời gian chờ trước khi tự động đóng câu đố.
        private const float completionDelay = 1.2f;
        private float completionTime = -1f;

        private Rect boardRect;

        private CursorLockMode previousCursorLock;
        private bool previousCursorVisible;
        private float previousTimeScale;

        private System.Action onSolved;

        private Texture2D roundedTexture;
        private Texture2D circleTexture;

        public bool IsOpen => isOpen;

        private void Awake()
        {
            if (puzzle == null)
                puzzle = GetComponent<GeneratorPuzzle>();

            roundedTexture = CreateShapeTexture(false);
            circleTexture = CreateShapeTexture(true);
        }

        // Mở câu đố.
        public void OpenPuzzle(System.Action solvedCallback)
        {
            if (isOpen || puzzle == null)
                return;

            onSolved = solvedCallback;

            puzzle.ResetPuzzle();

            completionTime = -1f;

            previousCursorLock = Cursor.lockState;
            previousCursorVisible = Cursor.visible;
            previousTimeScale = Time.timeScale;

            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;

            Time.timeScale = 0f;

            isDragging = false;
            isOpen = true;
        }

        // Đóng câu đố và khôi phục trạng thái game.
        public void ClosePuzzle()
        {
            if (!isOpen)
                return;

            isOpen = false;
            isDragging = false;

            Cursor.lockState = previousCursorLock;
            Cursor.visible = previousCursorVisible;

            Time.timeScale = previousTimeScale;

            onSolved = null;
        }

        private void OnGUI()
        {
            if (!isOpen || puzzle == null)
                return;

            GUI.depth = -100;

            DrawBackground();
            DrawHeader();

            if (!isOpen)
                return;

            DrawProgress();
            DrawBoard();

            if (!puzzle.IsCompleted)
                HandleMouse();

            if (!isOpen)
                return;

            DrawFooter();

            // Chờ 1,2 giây trước khi tự động đóng câu đố.
            if (puzzle.IsCompleted)
            {
                if (completionTime < 0f)
                    completionTime = Time.unscaledTime;

                if (Time.unscaledTime - completionTime
                    >= completionDelay)
                {
                    var callback = onSolved;

                    ClosePuzzle();

                    callback?.Invoke();

                    return;
                }
            }
        }

        // Vẽ nền toàn màn hình.
        private void DrawBackground()
        {
            DrawRect(
                new Rect(0, 0, Screen.width, Screen.height),
                backgroundColor);
        }

        // Tiêu đề và các nút điều khiển.
        private void DrawHeader()
        {
            GUIStyle titleStyle =
                new GUIStyle(GUI.skin.label);

            titleStyle.fontSize = 30;
            titleStyle.fontStyle = FontStyle.Bold;
            titleStyle.alignment = TextAnchor.MiddleCenter;
            titleStyle.normal.textColor = Color.white;

            GUI.Label(
                new Rect(0, 25, Screen.width, 50),
                "POWER CIRCUIT",
                titleStyle);

            // Ẩn nút Back và Reset khi đã hoàn thành.
            if (puzzle.IsCompleted)
                return;

            if (GUI.Button(
                new Rect(30, 25, 90, 40), "BACK"))
            {
                ClosePuzzle();
            }

            if (GUI.Button(
                new Rect(Screen.width - 120, 25, 90, 40),
                "RESET"))
            {
                puzzle.ResetPuzzle();
                isDragging = false;
            }
        }

        // Thanh tiến trình số ô đã nối.
        private void DrawProgress()
        {
            float width = Mathf.Min(
                440f, Screen.width * 0.7f);

            Rect bar = new Rect(
                (Screen.width - width) / 2f,
                90f,
                width,
                30f);

            DrawRect(bar, normalColor);

            float progress =
                (float)puzzle.VisitedCells /
                Mathf.Max(1, puzzle.TotalCells);

            DrawRect(
                new Rect(
                    bar.x,
                    bar.y,
                    bar.width * progress,
                    bar.height),
                progressColor);

            GUIStyle style =
                new GUIStyle(GUI.skin.label);

            style.fontSize = 20;
            style.alignment = TextAnchor.MiddleCenter;
            style.normal.textColor = Color.white;

            GUI.Label(
                bar,
                $"{puzzle.VisitedCells}/{puzzle.TotalCells}",
                style);
        }

        // Vẽ toàn bộ bàn chơi.
        private void DrawBoard()
        {
            float step = cellSize + cellGap;

            float width =
                puzzle.Columns * step - cellGap;

            float height =
                puzzle.Rows * step - cellGap;

            boardRect = new Rect(
                (Screen.width - width) / 2f,
                (Screen.height - height) / 2f,
                width,
                height);

            for (int y = 0; y < puzzle.Rows; y++)
            {
                for (int x = 0; x < puzzle.Columns; x++)
                {
                    Vector2Int cell =
                        new Vector2Int(x, y);

                    if (!puzzle.IsValidCell(cell))
                        continue;

                    Rect rect = GetCellRect(cell);

                    Color color = puzzle.IsVisited(cell)
                        ? visitedColor
                        : normalColor;

                    DrawTexture(
                        rect, roundedTexture, color);
                }
            }

            DrawPath();
        }

        // Tính vị trí hiển thị của một ô.
        private Rect GetCellRect(Vector2Int cell)
        {
            float step = cellSize + cellGap;

            return new Rect(
                boardRect.x + cell.x * step,
                boardRect.y + cell.y * step,
                cellSize,
                cellSize);
        }

        // Vẽ đường nối giữa các ô.
        private void DrawPath()
        {
            var path = puzzle.Path;

            for (int i = 1; i < path.Count; i++)
            {
                Vector2 a =
                    GetCellRect(path[i - 1]).center;

                Vector2 b =
                    GetCellRect(path[i]).center;

                DrawLine(a, b);
            }

            // Vẽ các điểm nối tròn.
            foreach (Vector2Int cell in path)
            {
                Vector2 center =
                    GetCellRect(cell).center;

                DrawCircle(center, lineWidth);
            }

            // Điểm bắt đầu.
            Vector2 start =
                GetCellRect(puzzle.StartCell).center;

            DrawCircle(start, cellSize * 0.55f);
        }

        // Nhận thao tác giữ và kéo chuột trái.
        private void HandleMouse()
        {
            Event e = Event.current;

            if (e.type == EventType.KeyDown &&
                e.keyCode == KeyCode.Escape)
            {
                ClosePuzzle();
                e.Use();
                return;
            }

            if (puzzle.IsCompleted)
                return;

            if (e.type == EventType.MouseDown &&
                e.button == 0)
            {
                Vector2Int cell =
                    GetMouseCell(e.mousePosition);

                Vector2Int last =
                    puzzle.Path[puzzle.Path.Count - 1];

                if (cell == last)
                {
                    isDragging = true;
                    e.Use();
                }
            }

            if (e.type == EventType.MouseDrag &&
                isDragging)
            {
                Vector2Int cell =
                    GetMouseCell(e.mousePosition);

                puzzle.TryMove(cell);

                e.Use();
            }

            if (e.type == EventType.MouseUp &&
                e.button == 0)
            {
                isDragging = false;
            }
        }

        // Chuyển vị trí chuột thành tọa độ ô.
        private Vector2Int GetMouseCell(Vector2 mouse)
        {
            float step = cellSize + cellGap;

            int x = Mathf.FloorToInt(
                (mouse.x - boardRect.x) / step);

            int y = Mathf.FloorToInt(
                (mouse.y - boardRect.y) / step);

            Vector2Int cell = new Vector2Int(x, y);

            if (!puzzle.IsValidCell(cell))
                return new Vector2Int(-1, -1);

            if (!GetCellRect(cell).Contains(mouse))
                return new Vector2Int(-1, -1);

            return cell;
        }

        // Hiển thị hướng dẫn hoặc kết quả.
        private void DrawFooter()
        {
            GUIStyle style =
                new GUIStyle(GUI.skin.label);

            style.fontSize = 20;
            style.alignment = TextAnchor.MiddleCenter;
            style.normal.textColor = Color.white;

            if (puzzle.IsCompleted)
            {
                style.fontSize = 28;
                style.fontStyle = FontStyle.Bold;

                style.normal.textColor =
                    new Color32(113, 230, 160, 255);

                GUI.Label(
                    new Rect(
                        0,
                        Screen.height - 100,
                        Screen.width,
                        40),
                    "CIRCUIT COMPLETE",
                    style);

                return;
            }

            GUI.Label(
                new Rect(
                    0,
                    Screen.height - 100,
                    Screen.width,
                    40),
                "Connect all cells to restore power.",
                style);
        }

        private void DrawLine(Vector2 a, Vector2 b)
        {
            Rect rect;

            if (Mathf.Approximately(a.y, b.y))
            {
                rect = new Rect(
                    Mathf.Min(a.x, b.x),
                    a.y - lineWidth / 2f,
                    Mathf.Abs(a.x - b.x),
                    lineWidth);
            }
            else
            {
                rect = new Rect(
                    a.x - lineWidth / 2f,
                    Mathf.Min(a.y, b.y),
                    lineWidth,
                    Mathf.Abs(a.y - b.y));
            }

            DrawRect(rect, pathColor);
        }

        private void DrawCircle(
            Vector2 center, float diameter)
        {
            Rect rect = new Rect(
                center.x - diameter / 2f,
                center.y - diameter / 2f,
                diameter,
                diameter);

            DrawTexture(rect, circleTexture, pathColor);
        }

        private void DrawRect(Rect rect, Color color)
        {
            DrawTexture(
                rect, Texture2D.whiteTexture, color);
        }

        private void DrawTexture(
            Rect rect, Texture2D texture, Color color)
        {
            Color previousColor = GUI.color;

            GUI.color = color;

            GUI.DrawTexture(rect, texture);

            GUI.color = previousColor;
        }

        // Tạo texture ô bo góc hoặc hình tròn.
        private Texture2D CreateShapeTexture(bool circle)
        {
            int size = 64;

            Texture2D texture =
                new Texture2D(
                    size, size, TextureFormat.RGBA32, false);

            float radius = circle ? 31f : 8f;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = Mathf.Max(
                        Mathf.Abs(x - 31.5f) -
                        (31.5f - radius), 0f);

                    float dy = Mathf.Max(
                        Mathf.Abs(y - 31.5f) -
                        (31.5f - radius), 0f);

                    float distance =
                        Mathf.Sqrt(dx * dx + dy * dy);

                    float alpha =
                        Mathf.Clamp01(radius - distance + 0.5f);

                    texture.SetPixel(
                        x, y, new Color(1, 1, 1, alpha));
                }
            }

            texture.Apply();

            texture.filterMode = FilterMode.Bilinear;
            texture.wrapMode = TextureWrapMode.Clamp;

            return texture;
        }

        private void OnDisable()
        {
            ClosePuzzle();
        }

        private void OnDestroy()
        {
            if (roundedTexture != null)
                Destroy(roundedTexture);

            if (circleTexture != null)
                Destroy(circleTexture);
        }
    }
}
