using System;
using System.Collections.Generic;
using FantasySim.Core;
using Groundwork.Foundation;

namespace FantasySim.Simulation.Social
{
    public enum Bond { Acquaintance, Kin, Partner, Rival }

    /// <summary>What someone has done to make another think badly of them.</summary>
    public enum Hurt
    {
        None,
        /// <summary>Something the chronicle tells about, in the hour of <see cref="Relationship.HurtTick"/>.</summary>
        Story,
        Blow,
        /// <summary>They killed <see cref="Relationship.HurtAbout"/>.</summary>
        Killing,
        Theft,
        Quarrel,
        Belief,
        Shrine,
        /// <summary>They ate what nobody eats there.</summary>
        Taboo,
        /// <summary>They raised the dead.</summary>
        Necromancy,
        /// <summary>They stole a treasure. The number of <see cref="Relationship.HurtAbout"/> is that of the artifact.</summary>
        Treasure,
        /// <summary>People heard what they had done elsewhere. The number of <see cref="Relationship.HurtAbout"/> is that of the rumour.</summary>
        Rumour,
    }

    public sealed class Relationship
    {
        public EntityId Other { get; }
        /// <summary>-100 (hatred) .. +100 (devotion).</summary>
        public float Opinion { get; set; }
        /// <summary>How well they know each other, 0..1.</summary>
        public float Familiarity { get; set; }
        public Bond Bond { get; set; }
        public long LastInteraction { get; set; }

        /// <summary>The worst that the other has done, for as long as there are hard feelings about it. This only explains the opinion and never changes it.</summary>
        public Hurt Worst { get; private set; }
        public long HurtTick { get; private set; }
        /// <summary>Whom it was about, if it was about a third person.</summary>
        public EntityId HurtAbout { get; private set; }
        private float _hurtBy;

        public Relationship(EntityId other) { Other = other; }

        public bool IsFriend => Opinion >= 30f;
        public bool IsEnemy => Opinion <= -40f;

        internal void Remember(Hurt hurt, float delta, long tick, EntityId about)
        {
            if (Opinion < 0f && delta > _hurtBy) return; // there is something worse
            Worst = hurt; _hurtBy = delta; HurtTick = tick; HurtAbout = about;
        }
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

        /// <summary>Changes an opinion. Whoever does the hurting says how, and about whom, unless the chronicle tells it anyway.</summary>
        public void Adjust(EntityId other, float delta, long tick, float familiarity = 0.05f, Hurt hurt = Hurt.Story, EntityId about = default)
        {
            var r = GetOrCreate(other);
            if (delta < 0f) r.Remember(hurt, delta, tick, about);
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
