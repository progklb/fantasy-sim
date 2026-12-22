using System;
using System.Collections.Generic;
using System.Linq;
using FantasySim.Core;
using FantasySim.World.Map;
using Groundwork.Foundation;

namespace FantasySim.World.Structures
{
    /// <summary>Owns all structures and keeps the tile → structure index in sync.</summary>
    public sealed class StructureRegistry
    {
        private readonly OrderedMap<EntityId, Structure> _byId = new OrderedMap<EntityId, Structure>();
        private readonly WorldMap _map;

        public StructureRegistry(WorldMap map) { _map = map; }

        public IEnumerable<Structure> All => _byId.Values;
        public int Count => _byId.Count;

        public Structure? Get(EntityId id) => _byId.TryGetValue(id, out var s) ? s : null;

        public Structure? At(GridPoint p)
        {
            if (!_map.InBounds(p)) return null;
            var id = _map[p].StructureId;
            return id.IsNone ? null : Get(id);
        }

        public bool CanBuildAt(GridPoint p)
        {
            if (!_map.InBounds(p)) return false;
            var t = _map[p];
            return t.IsPassable && !t.IsWater && t.StructureId.IsNone && !t.IsBurning;
        }

        public Structure Add(Structure s)
        {
            if (!CanBuildAt(s.Position)) throw new InvalidOperationException($"Cannot build at {s.Position}");
            _byId[s.Id] = s;
            _map[s.Position].StructureId = s.Id;
            return s;
        }

        public void Remove(Structure s)
        {
            if (!_byId.Remove(s.Id)) return;
            if (_map[s.Position].StructureId == s.Id) _map[s.Position].StructureId = EntityId.None;
        }

        public IEnumerable<Structure> Near(GridPoint p, int radius)
            => _byId.Values.Where(s => s.Position.StepsTo(p) <= radius);

        public Structure? Nearest(GridPoint p, int radius, Func<Structure, bool> predicate)
        {
            Structure? best = null;
            int bestD = int.MaxValue;
            foreach (var s in _byId.Values)
            {
                int d = s.Position.StepsTo(p);
                if (d > radius || d >= bestD || !predicate(s)) continue;
                best = s; bestD = d;
            }
            return best;
        }

        /// <summary>Total warmth bonus (°C) at a position from fires and shelters.</summary>
        public float WarmthAt(GridPoint p)
        {
            float best = 0f;
            foreach (var s in _byId.Values)
            {
                if (!s.IsComplete) continue;
                int d = s.Position.StepsTo(p);
                if (d > s.Spec.WarmthRadius) continue;
                float w = s.CurrentWarmth * (d == 0 ? 1f : 0.6f);
                if (w > best) best = w;
            }
            return best;
        }
    }
}
