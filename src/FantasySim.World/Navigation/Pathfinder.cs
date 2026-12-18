using System;
using System.Collections.Generic;
using FantasySim.Core;
using FantasySim.World.Map;

namespace FantasySim.World.Navigation
{
    /// <summary>
    /// A* over the tile grid with terrain move costs. A node budget caps work per query so
    /// thousands of agents stay cheap; when the budget runs out the best partial path is returned.
    /// </summary>
    public sealed class Pathfinder
    {
        private readonly WorldMap _map;
        private readonly float[] _gScore;
        private readonly int[] _cameFrom;
        private readonly int[] _visitStamp;
        private int _stamp;

        public int NodeBudget { get; set; } = 1500;

        public Pathfinder(WorldMap map)
        {
            _map = map;
            int n = map.Width * map.Height;
            _gScore = new float[n];
            _cameFrom = new int[n];
            _visitStamp = new int[n];
        }

        private int Index(GridPoint p) => p.Y * _map.Width + p.X;
        private GridPoint Point(int i) => new GridPoint(i % _map.Width, i / _map.Width);

        /// <summary>
        /// Returns the steps from start (exclusive) to goal (inclusive), or an empty list if unreachable.
        /// <paramref name="canEnter"/> may further restrict tiles (defaults to passable terrain).
        /// </summary>
        public List<GridPoint> FindPath(GridPoint start, GridPoint goal, Func<Tile, bool>? canEnter = null)
        {
            var result = new List<GridPoint>();
            if (!_map.InBounds(start) || !_map.InBounds(goal) || start == goal) return result;
            canEnter ??= t => t.IsPassable;

            _stamp++;
            if (_stamp == int.MaxValue) { Array.Clear(_visitStamp, 0, _visitStamp.Length); _stamp = 1; }

            var open = new PriorityQueue();
            int startI = Index(start), goalI = Index(goal);
            _gScore[startI] = 0f;
            _cameFrom[startI] = -1;
            _visitStamp[startI] = _stamp;
            open.Push(startI, Heuristic(start, goal));

            int bestI = startI;
            float bestH = Heuristic(start, goal);
            int expanded = 0;

            while (open.Count > 0 && expanded < NodeBudget)
            {
                int current = open.Pop();
                if (current == goalI) { bestI = goalI; break; }
                expanded++;
                var cp = Point(current);

                foreach (var d in GridPoint.Directions8)
                {
                    var np = cp + d;
                    if (!_map.InBounds(np)) continue;
                    var tile = _map[np];
                    bool isGoal = np == goal;
                    if (!isGoal && !canEnter(tile)) continue;
                    // No corner cutting through blocked diagonals.
                    if (d.X != 0 && d.Y != 0)
                    {
                        if (!canEnter(_map[new GridPoint(cp.X + d.X, cp.Y)]) && !canEnter(_map[new GridPoint(cp.X, cp.Y + d.Y)])) continue;
                    }
                    int ni = Index(np);
                    float step = (d.X != 0 && d.Y != 0 ? 1.414f : 1f) * TerrainInfo.MoveCost(tile.Terrain);
                    float g = _gScore[current] + step;
                    if (_visitStamp[ni] == _stamp && g >= _gScore[ni]) continue;
                    _visitStamp[ni] = _stamp;
                    _gScore[ni] = g;
                    _cameFrom[ni] = current;
                    float h = Heuristic(np, goal);
                    open.Push(ni, g + h);
                    if (h < bestH) { bestH = h; bestI = ni; }
                }
            }

            for (int i = bestI; i != startI && i >= 0; i = _cameFrom[i]) result.Add(Point(i));
            result.Reverse();
            return result;
        }

        private static float Heuristic(GridPoint a, GridPoint b) => a.StepsTo(b);

        /// <summary>Minimal binary heap keyed by float priority.</summary>
        private sealed class PriorityQueue
        {
            private readonly List<(int item, float pri)> _heap = new List<(int, float)>();
            public int Count => _heap.Count;

            public void Push(int item, float pri)
            {
                _heap.Add((item, pri));
                int i = _heap.Count - 1;
                while (i > 0)
                {
                    int parent = (i - 1) / 2;
                    if (_heap[parent].pri <= _heap[i].pri) break;
                    (_heap[parent], _heap[i]) = (_heap[i], _heap[parent]);
                    i = parent;
                }
            }

            public int Pop()
            {
                int top = _heap[0].item;
                int last = _heap.Count - 1;
                _heap[0] = _heap[last];
                _heap.RemoveAt(last);
                int i = 0;
                while (true)
                {
                    int l = i * 2 + 1, r = l + 1, s = i;
                    if (l < _heap.Count && _heap[l].pri < _heap[s].pri) s = l;
                    if (r < _heap.Count && _heap[r].pri < _heap[s].pri) s = r;
                    if (s == i) break;
                    (_heap[s], _heap[i]) = (_heap[i], _heap[s]);
                    i = s;
                }
                return top;
            }
        }
    }
}
