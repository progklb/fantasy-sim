using System;

namespace FantasySim.Magic
{
    /// <summary>A reservoir of magical energy that regenerates over time.</summary>
    public sealed class ManaPool
    {
        public float Current { get; private set; }
        public float Max { get; private set; }
        /// <summary>Mana regained per hour before modifiers.</summary>
        public float RegenPerHour { get; set; }

        public ManaPool(float max, float regenPerHour)
        {
            Max = Math.Max(0f, max);
            Current = Max;
            RegenPerHour = regenPerHour;
        }

        public float Fraction => Max <= 0 ? 0f : Current / Max;
        public bool HasMagic => Max > 0f;

        public bool CanSpend(float amount) => Current >= amount;

        public bool TrySpend(float amount)
        {
            if (Current < amount) return false;
            Current -= amount;
            return true;
        }

        public void Restore(float amount) => Current = Math.Min(Max, Current + Math.Max(0f, amount));

        public void Regenerate(float hours, float multiplier = 1f) => Restore(RegenPerHour * hours * multiplier);

        public void SetMax(float max, bool fill = false)
        {
            Max = Math.Max(0f, max);
            Current = fill ? Max : Math.Min(Current, Max);
        }

        public void Drain() => Current = 0f;
    }
}
