using System.Collections.Generic;

namespace FantasySim.Simulation.Creatures
{
    public enum StatusKind
    {
        /// <summary>Divine favour: +2 to rolls, slower need decay.</summary>
        Blessed,
        /// <summary>Divine disfavour: -2 to rolls.</summary>
        Cursed,
        /// <summary>Contagious plague; drains health, spreads to neighbours.</summary>
        Diseased,
        /// <summary>Bardic inspiration: braver and more sociable.</summary>
        Inspired,
        /// <summary>Arcane ward: +3 armour.</summary>
        Warded,
        /// <summary>Recently gave birth / wounded: cannot conceive.</summary>
        Recovering,
        /// <summary>Bound to a necromancer's will.</summary>
        Thrall,
        /// <summary>Healing over time from potions, herbs or a unicorn's presence.</summary>
        Regenerating,
        /// <summary>Survived the plague and cannot catch it again for a while.</summary>
        Immune,
        /// <summary>Made ill by a cursed thing: drains health and stops healing, but does not spread.</summary>
        Wasting
    }

    public sealed class StatusEffect
    {
        public StatusKind Kind { get; }
        public long ExpiresAt { get; set; }
        public StatusEffect(StatusKind kind, long expiresAt) { Kind = kind; ExpiresAt = expiresAt; }
    }

    public sealed class StatusEffects
    {
        private readonly List<StatusEffect> _effects = new List<StatusEffect>();

        public IReadOnlyList<StatusEffect> All => _effects;

        public bool Has(StatusKind kind)
        {
            foreach (var e in _effects) if (e.Kind == kind) return true;
            return false;
        }

        public void Apply(StatusKind kind, long until)
        {
            foreach (var e in _effects)
            {
                if (e.Kind != kind) continue;
                if (until > e.ExpiresAt) e.ExpiresAt = until;
                return;
            }
            _effects.Add(new StatusEffect(kind, until));
        }

        public void Remove(StatusKind kind) => _effects.RemoveAll(e => e.Kind == kind);

        public void Expire(long tick) => _effects.RemoveAll(e => e.ExpiresAt <= tick);
    }
}
