using System;
using System.Collections.Generic;
using FantasySim.Core;
using Groundwork.Foundation;

namespace FantasySim.Simulation.Social
{
    public enum Bond { Acquaintance, Kin, Partner, Rival }

    public sealed class Relationship
    {
        public EntityId Other { get; }
        /// <summary>-100 (hatred) .. +100 (devotion).</summary>
        public float Opinion { get; set; }
        /// <summary>How well they know each other, 0..1.</summary>
        public float Familiarity { get; set; }
        public Bond Bond { get; set; }
        public long LastInteraction { get; set; }

        public Relationship(EntityId other) { Other = other; }

        public bool IsFriend => Opinion >= 30f;
        public bool IsEnemy => Opinion <= -40f;
    }

    /// <summary>A creature's opinions of the others it has met.</summary>
    public sealed class Relationships
    {
        private readonly OrderedMap<EntityId, Relationship> _map = new OrderedMap<EntityId, Relationship>();
        public int MaxTracked { get; set; } = 40;

        public IEnumerable<Relationship> All => _map.Values;
        public int Count => _map.Count;

        public Relationship? Get(EntityId other) => _map.TryGetValue(other, out var r) ? r : null;

        public float Opinion(EntityId other) => _map.TryGetValue(other, out var r) ? r.Opinion : 0f;

        public Relationship GetOrCreate(EntityId other, float initialOpinion = 0f)
        {
            if (_map.TryGetValue(other, out var r)) return r;
            if (_map.Count >= MaxTracked) PruneWeakest();
            r = new Relationship(other) { Opinion = initialOpinion };
            _map[other] = r;
            return r;
        }

        public void Adjust(EntityId other, float delta, long tick, float familiarity = 0.05f)
        {
            var r = GetOrCreate(other);
            r.Opinion = Math.Max(-100f, Math.Min(100f, r.Opinion + delta));
            r.Familiarity = Math.Min(1f, r.Familiarity + familiarity);
            r.LastInteraction = tick;
            if (r.Bond == Bond.Acquaintance && r.Opinion <= -50f) r.Bond = Bond.Rival;
        }

        public void Forget(EntityId other) => _map.Remove(other);

        private void PruneWeakest()
        {
            Relationship? weakest = null;
            foreach (var r in _map.Values)
            {
                if (r.Bond == Bond.Kin || r.Bond == Bond.Partner) continue;
                if (weakest == null || Math.Abs(r.Opinion) * r.Familiarity < Math.Abs(weakest.Opinion) * weakest.Familiarity) weakest = r;
            }
            if (weakest != null) _map.Remove(weakest.Other);
        }

        /// <summary>Opinions drift slowly toward neutral over time unless renewed.</summary>
        public void Fade(float amount)
        {
            foreach (var r in _map.Values)
            {
                if (r.Bond == Bond.Kin || r.Bond == Bond.Partner) continue;
                if (r.Opinion > 0) r.Opinion = Math.Max(0, r.Opinion - amount);
                else if (r.Opinion < 0) r.Opinion = Math.Min(0, r.Opinion + amount * 0.5f);
            }
        }
    }
}
