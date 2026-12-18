using System;

namespace FantasySim.Needs
{
    /// <summary>
    /// Describes one kind of need (hunger, warmth, ...). Definitions are shared data;
    /// each creature owns <see cref="Need"/> instances that reference them.
    /// </summary>
    public sealed class NeedDefinition
    {
        public string Key { get; }
        public string DisplayName { get; }

        /// <summary>How much satisfaction (0..1 scale) is lost per in-world hour at multiplier 1.</summary>
        public float DecayPerHour { get; }

        /// <summary>Below this satisfaction level the need is critical and may harm the creature.</summary>
        public float CriticalThreshold { get; }

        /// <summary>Health damage per hour (in hit points) while critical. Zero for needs that never harm.</summary>
        public float HarmPerHour { get; }

        /// <summary>Relative importance used when turning satisfaction into urgency.</summary>
        public float Weight { get; }

        public NeedDefinition(string key, string displayName, float decayPerHour,
            float criticalThreshold = 0.1f, float harmPerHour = 0f, float weight = 1f)
        {
            if (string.IsNullOrEmpty(key)) throw new ArgumentException("Key required", nameof(key));
            Key = key;
            DisplayName = displayName;
            DecayPerHour = decayPerHour;
            CriticalThreshold = criticalThreshold;
            HarmPerHour = harmPerHour;
            Weight = weight;
        }

        public override string ToString() => DisplayName;
    }

    /// <summary>The standard needs used by the fantasy simulation. Other games can define their own.</summary>
    public static class StandardNeeds
    {
        // Rates are per hour. E.g. hunger 1/60 means a full belly lasts about 2.5 days.
        public static readonly NeedDefinition Hunger = new NeedDefinition("hunger", "Food", 1f / 60f, 0.12f, 0.2f, 1.0f);
        public static readonly NeedDefinition Thirst = new NeedDefinition("thirst", "Water", 1f / 40f, 0.12f, 0.35f, 1.1f);
        public static readonly NeedDefinition Rest = new NeedDefinition("rest", "Rest", 1f / 20f, 0.08f, 0.1f, 0.8f);
        public static readonly NeedDefinition Warmth = new NeedDefinition("warmth", "Warmth", 1f / 24f, 0.15f, 0.25f, 0.9f);
        public static readonly NeedDefinition Social = new NeedDefinition("social", "Company", 1f / 72f, 0.05f, 0f, 0.4f);
        public static readonly NeedDefinition Libido = new NeedDefinition("libido", "Romance", 1f / 96f, 0.0f, 0f, 0.5f);
        public static readonly NeedDefinition Safety = new NeedDefinition("safety", "Safety", 0f, 0.2f, 0f, 1.5f);

        public static readonly NeedDefinition[] All = { Hunger, Thirst, Rest, Warmth, Social, Libido, Safety };
    }
}
