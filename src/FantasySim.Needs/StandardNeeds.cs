using Groundwork.Needs;

namespace FantasySim.Needs
{
    /// <summary>The needs that creatures in this world have.</summary>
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
