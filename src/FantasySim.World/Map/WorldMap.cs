using System;
using System.Collections.Generic;
using Groundwork.Foundation;

namespace FantasySim.World.Map
{
    /// <summary>A rectangular grid of tiles with spatial query helpers.</summary>
    public sealed class WorldMap
    {
        private readonly Tile[] _tiles;

        public int Width { get; }
        public int Height { get; }

        public WorldMap(int width, int height)
        {
            if (width < 8 || height < 8) throw new ArgumentException("World must be at least 8x8.");
            Width = width;
            Height = height;
            _tiles = new Tile[width * height];
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                    _tiles[y * width + x] = new Tile(new GridPoint(x, y));
        }

        private int[]? _region;
        private int _largestRegion = -1;

        /// <summary>
        /// Id of the connected land mass a tile belongs to (-1 for impassable tiles). Computed lazily by flood fill;
        /// call <see cref="InvalidateRegions"/> if terrain changes.
        /// </summary>
        public int RegionOf(GridPoint p)
        {
            if (_region == null) ComputeRegions();
            return _region![p.Y * Width + p.X];
        }

        /// <summary>True when the tile is on the largest connected land mass (the "mainland").</summary>
        public bool IsMainland(GridPoint p) => RegionOf(p) == _largestRegion && _largestRegion >= 0;

        public void InvalidateRegions() { _region = null; _largestRegion = -1; }

        private void ComputeRegions()
        {
            _region = new int[_tiles.Length];
            for (int i = 0; i < _region.Length; i++) _region[i] = -1;
            var sizes = new List<int>();
            var stack = new Stack<int>();
            for (int i = 0; i < _tiles.Length; i++)
            {
                if (_region[i] >= 0 || !_tiles[i].IsPassable || _tiles[i].IsWater && _tiles[i].Terrain != Terrain.ShallowWater) continue;
                int id = sizes.Count, size = 0;
                _region[i] = id;
                stack.Push(i);
                while (stack.Count > 0)
                {
                    int cur = stack.Pop();
                    size++;
                    var cp = _tiles[cur].Position;
                    foreach (var d in GridPoint.Directions8)
                    {
                        var np = cp + d;
                        if (!InBounds(np)) continue;
                        int ni = np.Y * Width + np.X;
                        if (_region[ni] >= 0 || !_tiles[ni].IsPassable) continue;
                        _region[ni] = id;
                        stack.Push(ni);
                    }
                }
                sizes.Add(size);
            }
            int best = -1;
            for (int i = 0; i < sizes.Count; i++) if (best < 0 || sizes[i] > sizes[best]) best = i;
            _largestRegion = best;
        }

        public bool InBounds(GridPoint p) => p.X >= 0 && p.Y >= 0 && p.X < Width && p.Y < Height;
        public bool InBounds(int x, int y) => x >= 0 && y >= 0 && x < Width && y < Height;

        public Tile this[GridPoint p] => _tiles[p.Y * Width + p.X];
        public Tile this[int x, int y] => _tiles[y * Width + x];

        public Tile? TryGet(GridPoint p) => InBounds(p) ? this[p] : null;

        public IEnumerable<Tile> AllTiles => _tiles;

        public GridPoint Clamp(GridPoint p)
            => new GridPoint(Math.Max(0, Math.Min(Width - 1, p.X)), Math.Max(0, Math.Min(Height - 1, p.Y)));

        public bool IsWalkable(GridPoint p) => InBounds(p) && this[p].IsPassable;

        /// <summary>
        /// Finds the closest tile matching a predicate by scanning outward in square rings.
        /// Returns null if none found within <paramref name="radius"/>.
        /// </summary>
        public Tile? FindNearest(GridPoint origin, int radius, Func<Tile, bool> predicate)
        {
            if (InBounds(origin) && predicate(this[origin])) return this[origin];
            for (int r = 1; r <= radius; r++)
            {
                Tile? best = null;
                float bestDist = float.MaxValue;
                for (int dx = -r; dx <= r; dx++)
                {
                    TryRing(origin.X + dx, origin.Y - r);
                    TryRing(origin.X + dx, origin.Y + r);
                }
                for (int dy = -r + 1; dy <= r - 1; dy++)
                {
                    TryRing(origin.X - r, origin.Y + dy);
                    TryRing(origin.X + r, origin.Y + dy);
                }
                if (best != null) return best;

                void TryRing(int x, int y)
                {
                    if (!InBounds(x, y)) return;
                    var t = this[x, y];
                    if (!predicate(t)) return;
                    float d = t.Position.DistanceTo(origin);
                    if (d < bestDist) { best = t; bestDist = d; }
                }
            }
            return null;
        }

        /// <summary>All tiles within a square radius.</summary>
        public IEnumerable<Tile> TilesInRadius(GridPoint center, int radius)
        {
            for (int y = center.Y - radius; y <= center.Y + radius; y++)
                for (int x = center.X - radius; x <= center.X + radius; x++)
                    if (InBounds(x, y)) yield return this[x, y];
        }

        /// <summary>A random walkable tile (or null after many failed attempts).</summary>
        public Tile? RandomWalkable(Rng rng, Func<Tile, bool>? extra = null)
        {
            for (int i = 0; i < 2000; i++)
            {
                var t = _tiles[rng.Next(_tiles.Length)];
                if (t.IsPassable && !t.IsWater && IsMainland(t.Position) && (extra == null || extra(t))) return t;
            }
            return null;
        }

        public int Count(Func<Tile, bool> predicate)
        {
            int n = 0;
            foreach (var t in _tiles) if (predicate(t)) n++;
            return n;
        }
    }
}
