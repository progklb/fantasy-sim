using System;
using System.Collections.Generic;
using FantasySim.Core;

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
                if (t.IsPassable && !t.IsWater && (extra == null || extra(t))) return t;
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
