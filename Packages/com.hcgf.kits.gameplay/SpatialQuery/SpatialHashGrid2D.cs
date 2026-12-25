using System;

namespace HCGF.Kit.SpatialQuery
{
    /// <summary>
    /// Preallocated zero-GC uniform 2D spatial hash grid with O(1) cell verification (eliminating O(k^2) dedup scans).
    /// </summary>
    public sealed class SpatialHashGrid2D
    {
        private readonly float _invCellSize;
        private readonly int _bucketCount;
        private readonly int[] _bucketHeads;
        private readonly int[] _entryIds;
        private readonly float[] _entryX;
        private readonly float[] _entryY;
        private readonly int[] _entryCellX;
        private readonly int[] _entryCellY;
        private readonly int[] _entryNext;
        private int _count;

        public int Count => _count;
        public int Capacity => _entryIds.Length;

        public SpatialHashGrid2D(float cellSize, int maxEntities = 1024, int bucketCount = 512)
        {
            if (!(cellSize > 0f) || float.IsInfinity(cellSize)) throw new ArgumentOutOfRangeException(nameof(cellSize));
            if (maxEntities <= 0) throw new ArgumentOutOfRangeException(nameof(maxEntities));
            if (bucketCount <= 0) throw new ArgumentOutOfRangeException(nameof(bucketCount));

            _invCellSize = 1f / cellSize;
            _bucketCount = bucketCount;
            _bucketHeads = new int[bucketCount];
            _entryIds = new int[maxEntities];
            _entryX = new float[maxEntities];
            _entryY = new float[maxEntities];
            _entryCellX = new int[maxEntities];
            _entryCellY = new int[maxEntities];
            _entryNext = new int[maxEntities];
            Clear();
        }

        public void Clear()
        {
            _count = 0;
            for (var i = 0; i < _bucketHeads.Length; i++) _bucketHeads[i] = -1;
        }

        public bool Insert(int entityId, float x, float y)
        {
            if (_count >= _entryIds.Length || !IsFinite(x) || !IsFinite(y)) return false;
            var cx = FloorToInt(x * _invCellSize);
            var cy = FloorToInt(y * _invCellSize);
            var bucket = HashCell(cx, cy);

            var idx = _count++;
            _entryIds[idx] = entityId;
            _entryX[idx] = x;
            _entryY[idx] = y;
            _entryCellX[idx] = cx;
            _entryCellY[idx] = cy;
            _entryNext[idx] = _bucketHeads[bucket];
            _bucketHeads[bucket] = idx;
            return true;
        }

        public int QueryRadius(float x, float y, float radius, Span<int> outEntityIds)
        {
            if (!IsFinite(x) || !IsFinite(y) || !IsFinite(radius) || radius < 0f || outEntityIds.Length == 0 || _count == 0)
                return 0;

            var rSq = radius * radius;
            var minCx = FloorToInt((x - radius) * _invCellSize);
            var maxCx = FloorToInt((x + radius) * _invCellSize);
            var minCy = FloorToInt((y - radius) * _invCellSize);
            var maxCy = FloorToInt((y + radius) * _invCellSize);

            var found = 0;
            for (var cy = minCy; cy <= maxCy; cy++)
            {
                for (var cx = minCx; cx <= maxCx; cx++)
                {
                    var idx = _bucketHeads[HashCell(cx, cy)];
                    while (idx >= 0)
                    {
                        // O(1) exact cell check prevents hash-collision duplicates across overlapping cells
                        if (_entryCellX[idx] == cx && _entryCellY[idx] == cy)
                        {
                            var dx = _entryX[idx] - x;
                            var dy = _entryY[idx] - y;
                            if ((dx * dx + dy * dy) <= rSq)
                            {
                                outEntityIds[found++] = _entryIds[idx];
                                if (found >= outEntityIds.Length) return found;
                            }
                        }
                        idx = _entryNext[idx];
                    }
                }
            }
            return found;
        }

        private int HashCell(int cx, int cy)
        {
            unchecked
            {
                var h = (cx * 73856093) ^ (cy * 19349663);
                return (h & 0x7FFFFFFF) % _bucketCount;
            }
        }

        private static int FloorToInt(float v)
        {
            var i = (int)v;
            return v < i ? i - 1 : i;
        }

        private static bool IsFinite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);
    }
}
