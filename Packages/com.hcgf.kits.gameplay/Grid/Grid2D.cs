using System;

namespace HCGF.Kit.Grid
{
    public readonly struct GridCoord : IEquatable<GridCoord>
    {
        public readonly int X;
        public readonly int Y;
        public GridCoord(int x, int y) { X = x; Y = y; }
        public bool Equals(GridCoord other) => X == other.X && Y == other.Y;
        public override bool Equals(object obj) => obj is GridCoord c && Equals(c);
        public override int GetHashCode() => (X * 397) ^ Y;
        public static bool operator ==(GridCoord a, GridCoord b) => a.Equals(b);
        public static bool operator !=(GridCoord a, GridCoord b) => !a.Equals(b);
    }

    /// <summary>
    /// Flat-array zero-GC 2D grid for Merge, Match-3, and Puzzle gameplay.
    /// </summary>
    public sealed class Grid2D<TCell>
    {
        private readonly TCell[] _cells;
        private readonly bool[] _visitedScratch;
        private readonly int[] _queueScratch;

        public int Width { get; }
        public int Height { get; }
        public int CellCount => _cells.Length;

        public Grid2D(int width, int height)
        {
            if (width <= 0) throw new ArgumentOutOfRangeException(nameof(width));
            if (height <= 0) throw new ArgumentOutOfRangeException(nameof(height));
            Width = width;
            Height = height;
            _cells = new TCell[width * height];
            _visitedScratch = new bool[_cells.Length];
            _queueScratch = new int[_cells.Length];
        }

        public bool InBounds(int x, int y) => (uint)x < (uint)Width && (uint)y < (uint)Height;

        public ref TCell At(int x, int y)
        {
            if (!InBounds(x, y)) throw new ArgumentOutOfRangeException($"({x},{y}) out of bounds ({Width}x{Height}).");
            return ref _cells[y * Width + x];
        }

        public TCell Get(int x, int y) => At(x, y);
        public void Set(int x, int y, TCell value) => At(x, y) = value;

        public void Swap(int x1, int y1, int x2, int y2)
        {
            if (!InBounds(x1, y1)) throw new ArgumentOutOfRangeException($"({x1},{y1}) out of bounds ({Width}x{Height}).");
            if (!InBounds(x2, y2)) throw new ArgumentOutOfRangeException($"({x2},{y2}) out of bounds ({Width}x{Height}).");
            var i1 = y1 * Width + x1;
            var i2 = y2 * Width + x2;
            var tmp = _cells[i1];
            _cells[i1] = _cells[i2];
            _cells[i2] = tmp;
        }

        public void Clear() => Array.Clear(_cells, 0, _cells.Length);

        public int GetNeighbors4(int x, int y, Span<GridCoord> buffer)
        {
            if (!InBounds(x, y) || buffer.Length == 0) return 0;
            var count = 0;
            if (x > 0 && count < buffer.Length) buffer[count++] = new GridCoord(x - 1, y);
            if (x + 1 < Width && count < buffer.Length) buffer[count++] = new GridCoord(x + 1, y);
            if (y > 0 && count < buffer.Length) buffer[count++] = new GridCoord(x, y - 1);
            if (y + 1 < Height && count < buffer.Length) buffer[count++] = new GridCoord(x, y + 1);
            return count;
        }

        /// <summary>Zero-GC 4-connected flood-fill matching predicate from (startX, startY).</summary>
        public int FloodFill(int startX, int startY, Func<TCell, TCell, bool> matcher, Span<GridCoord> outCoords)
        {
            if (!InBounds(startX, startY) || matcher == null || outCoords.Length == 0) return 0;
            Array.Clear(_visitedScratch, 0, _visitedScratch.Length);
            var startIdx = startY * Width + startX;
            var origin = _cells[startIdx];
            var head = 0;
            var tail = 0;
            var found = 0;

            _visitedScratch[startIdx] = true;
            _queueScratch[tail++] = startIdx;

            while (head < tail && found < outCoords.Length)
            {
                var idx = _queueScratch[head++];
                var cx = idx % Width;
                var cy = idx / Width;
                outCoords[found++] = new GridCoord(cx, cy);

                TryEnqueue(cx - 1, cy, origin, matcher, ref tail);
                TryEnqueue(cx + 1, cy, origin, matcher, ref tail);
                TryEnqueue(cx, cy - 1, origin, matcher, ref tail);
                TryEnqueue(cx, cy + 1, origin, matcher, ref tail);
            }
            return found;
        }

        private void TryEnqueue(int x, int y, TCell origin, Func<TCell, TCell, bool> matcher, ref int tail)
        {
            if (!InBounds(x, y)) return;
            var idx = y * Width + x;
            if (_visitedScratch[idx]) return;
            if (!matcher(origin, _cells[idx])) return;
            _visitedScratch[idx] = true;
            _queueScratch[tail++] = idx;
        }
    }
}
