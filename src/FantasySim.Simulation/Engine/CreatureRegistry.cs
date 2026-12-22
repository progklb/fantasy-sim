using System;
using System.Collections.Generic;
using FantasySim.Core;
using FantasySim.Simulation.Creatures;
using Groundwork.Foundation;

namespace FantasySim.Simulation.Engine
{
    /// <summary>
    /// Stores living creatures with a bucketed spatial index for fast neighbourhood queries.
    /// </summary>
    public sealed class CreatureRegistry
    {
        private const int CellSize = 8;
        private readonly OrderedMap<EntityId, Creature> _byId = new OrderedMap<EntityId, Creature>();
        private readonly List<Creature> _list = new List<Creature>();
        private readonly List<Creature>[] _cells;
        private readonly int _cols, _rows;

        public CreatureRegistry(int width, int height)
        {
            _cols = (width + CellSize - 1) / CellSize;
            _rows = (height + CellSize - 1) / CellSize;
            _cells = new List<Creature>[_cols * _rows];
            for (int i = 0; i < _cells.Length; i++) _cells[i] = new List<Creature>();
        }

        public int Count => _list.Count;
        public IReadOnlyList<Creature> All => _list;

        public Creature? Get(EntityId id) => _byId.TryGetValue(id, out var c) ? c : null;

        private int CellIndex(GridPoint p)
        {
            int cx = Math.Max(0, Math.Min(_cols - 1, p.X / CellSize));
            int cy = Math.Max(0, Math.Min(_rows - 1, p.Y / CellSize));
            return cy * _cols + cx;
        }

        public void Add(Creature c)
        {
            _byId[c.Id] = c;
            _list.Add(c);
            _cells[CellIndex(c.Position)].Add(c);
        }

        public void Remove(Creature c)
        {
            if (!_byId.Remove(c.Id)) return;
            _list.Remove(c);
            _cells[CellIndex(c.Position)].Remove(c);
        }

        /// <summary>Moves a creature, keeping the spatial index consistent.</summary>
        public void Move(Creature c, GridPoint to)
        {
            int from = CellIndex(c.Position), dest = CellIndex(to);
            c.Position = to;
            if (from != dest)
            {
                _cells[from].Remove(c);
                _cells[dest].Add(c);
            }
        }

        /// <summary>Fills <paramref name="results"/> with living creatures within a square radius.</summary>
        public void Near(GridPoint p, int radius, List<Creature> results, Creature? exclude = null)
        {
            results.Clear();
            int minCx = Math.Max(0, (p.X - radius) / CellSize), maxCx = Math.Min(_cols - 1, (p.X + radius) / CellSize);
            int minCy = Math.Max(0, (p.Y - radius) / CellSize), maxCy = Math.Min(_rows - 1, (p.Y + radius) / CellSize);
            for (int cy = minCy; cy <= maxCy; cy++)
                for (int cx = minCx; cx <= maxCx; cx++)
                    foreach (var c in _cells[cy * _cols + cx])
                        if (c != exclude && c.IsAlive && c.Position.StepsTo(p) <= radius) results.Add(c);
        }

        public List<Creature> Near(GridPoint p, int radius, Creature? exclude = null)
        {
            var r = new List<Creature>();
            Near(p, radius, r, exclude);
            return r;
        }

        public int CountAt(GridPoint p)
        {
            int n = 0;
            foreach (var c in _cells[CellIndex(p)]) if (c.Position == p && c.IsAlive) n++;
            return n;
        }
    }
}
