using FantasySim.Simulation.Creatures;

namespace FantasySim.Simulation.Social
{
    /// <summary>Why people would follow someone. Whoever has the most when a season begins leads the village.</summary>
    public enum StandingReason { None, Renown, Experience, Charm, Age, Custom, Treasure, Support, Reputation }

    /// <summary>How much a village thinks of one of its people, and what for.</summary>
    public readonly struct Standing
    {
        public Creature Who { get; }
        public float Renown { get; }
        public float Experience { get; }
        public float Charm { get; }
        public float Age { get; }
        /// <summary>For following the calling that people here honour.</summary>
        public float Custom { get; }
        /// <summary>For the artifact they carry.</summary>
        public float Treasure { get; }
        /// <summary>For the neighbours who have promised to follow them.</summary>
        public float Support { get; }
        /// <summary>For what people have heard about them from elsewhere. Below 0 if it was bad.</summary>
        public float Reputation { get; }
        /// <summary>What it costs to have moved here only recently.</summary>
        public float Newcomer { get; }

        public float Total => Renown + Experience + Charm + Age + Custom + Treasure + Support + Reputation - Newcomer;

        internal Standing(Creature who, float renown, float experience, float charm, float age, float custom, float treasure, float support, float newcomer, float reputation = 0f)
        { Who = who; Renown = renown; Experience = experience; Charm = charm; Age = age; Custom = custom; Treasure = treasure; Support = support; Newcomer = newcomer; Reputation = reputation; }

        /// <summary>What sets them apart most from someone else, or from nobody in particular.</summary>
        public StandingReason ReasonOver(Standing? other)
        {
            var o = other ?? default;
            var best = StandingReason.None;
            float most = 0.5f;
            void Weigh(StandingReason reason, float mine, float theirs) { if (mine - theirs > most) { most = mine - theirs; best = reason; } }
            Weigh(StandingReason.Renown, Renown, o.Renown);
            Weigh(StandingReason.Experience, Experience, o.Experience);
            Weigh(StandingReason.Charm, Charm, o.Charm);
            Weigh(StandingReason.Age, Age, o.Age);
            Weigh(StandingReason.Custom, Custom, o.Custom);
            Weigh(StandingReason.Treasure, Treasure, o.Treasure);
            Weigh(StandingReason.Support, Support, o.Support);
            Weigh(StandingReason.Reputation, Reputation, o.Reputation);
            return best;
        }
    }
}
