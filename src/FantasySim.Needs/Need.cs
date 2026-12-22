using System;
using Groundwork.Foundation;

namespace FantasySim.Needs
{
    /// <summary>A creature's current state of one need. Satisfaction runs from 0 (desperate) to 1 (sated).</summary>
    public sealed class Need
    {
        public NeedDefinition Definition { get; }
        public float Satisfaction { get; private set; }

        /// <summary>Per-creature multiplier on decay (racial metabolism, constitution, traits...).</summary>
        public float DecayMultiplier { get; set; } = 1f;

        public Need(NeedDefinition definition, float initial = 1f)
        {
            Definition = definition ?? throw new ArgumentNullException(nameof(definition));
            Satisfaction = MathUtil.Clamp01(initial);
        }

        public bool IsCritical => Satisfaction <= Definition.CriticalThreshold;

        /// <summary>
        /// 0..1 urgency. Grows quadratically as satisfaction falls so desperate needs dominate decisions.
        /// </summary>
        public float Urgency
        {
            get
            {
                float lack = 1f - Satisfaction;
                float u = lack * lack;
                if (IsCritical) u = MathF.Min(1f, u + 0.25f);
                return u;
            }
        }

        public void Decay(float hours, float extraMultiplier = 1f)
            => Satisfaction = MathUtil.Clamp01(Satisfaction - Definition.DecayPerHour * DecayMultiplier * extraMultiplier * hours);

        public void Satisfy(float amount) => Satisfaction = MathUtil.Clamp01(Satisfaction + amount);

        public void Set(float value) => Satisfaction = MathUtil.Clamp01(value);

        public override string ToString() => $"{Definition.DisplayName}: {Satisfaction:P0}";
    }
}
