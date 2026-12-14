using System;
using System.Collections.Generic;
using UnityEngine;

namespace EvoDNA.Interaction
{
    public class GeneratorPuzzle : MonoBehaviour
    {
        private readonly int[,] board =
        {
            { 0, 1, 1, 0 },
            { 1, 1, 1, 1 },
            { 1, 1, 1, 1 },
            { 1, 1, 0, 0 }
        };

        private readonly List<Vector2Int> path =
            new List<Vector2Int>();

        private readonly Vector2Int startCell =
            new Vector2Int(0, 3);

        private bool isCompleted;

        public int Rows => board.GetLength(0);
        public int Columns => board.GetLength(1);

        public int TotalCells { get; private set; }
        public int VisitedCells => path.Count;
        public bool IsCompleted => isCompleted;
        public Vector2Int StartCell => startCell;

        public IReadOnlyList<Vector2Int> Path => path;

        public event Action OnPathChanged;
        public event Action OnPuzzleCompleted;

        private void Awake()
        {
            CountValidCells();
            ResetPuzzle();
        }

        private void CountValidCells()
        {
            TotalCells = 0;

            for (int y = 0; y < Rows; y++)
            {
                for (int x = 0; x < Columns; x++)
                {
                    if (board[y, x] == 1)
                        TotalCells++;
                }
            }
        }

        public bool IsValidCell(Vector2Int cell)
        {
            if (cell.x < 0 || cell.x >= Columns ||
                cell.y < 0 || cell.y >= Rows)
                return false;

            return board[cell.y, cell.x] == 1;
        }

        public bool IsVisited(Vector2Int cell)
        {
            return path.Contains(cell);
        }

        private bool IsAdjacent(Vector2Int a, Vector2Int b)
        {
            return Mathf.Abs(a.x - b.x) +
                   Mathf.Abs(a.y - b.y) == 1;
        }

        public bool TryMove(Vector2Int nextCell)
        {
            if (isCompleted || !IsValidCell(nextCell))
                return false;

            Vector2Int lastCell = path[path.Count - 1];

            if (!IsAdjacent(lastCell, nextCell))
                return false;

            if (path.Count >= 2 &&
                nextCell == path[path.Count - 2])
            {
                path.RemoveAt(path.Count - 1);
                OnPathChanged?.Invoke();
                return true;
            }

            if (IsVisited(nextCell))
                return false;

            path.Add(nextCell);

            OnPathChanged?.Invoke();

            CheckCompletion();

            return true;
        }

        private void CheckCompletion()
        {
            if (VisitedCells != TotalCells)
                return;

            isCompleted = true;

            Debug.Log("[GeneratorPuzzle] Hoàn thành mạch điện!");

            OnPuzzleCompleted?.Invoke();
        }

        public void ResetPuzzle()
        {
            path.Clear();

            path.Add(startCell);

            isCompleted = false;

            OnPathChanged?.Invoke();

            Debug.Log($"[GeneratorPuzzle] {VisitedCells}/{TotalCells}");
        }
    }
}