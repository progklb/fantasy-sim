using System.Collections.Generic;
using FantasySim.Simulation.Creatures;
using FantasySim.Simulation.Social;

namespace FantasySim.Simulation.History
{
    /// <summary>One person thinks badly of another.</summary>
    public sealed class Grudge
    {
        public Creature Who { get; }
        public Creature Whom { get; }
        /// <summary>-100 (hatred) .. 0.</summary>
        public float Opinion { get; }
        /// <summary>"hates", "cannot stand", "resents" or "is wary of", to go between the two names.</summary>
        public string Feeling { get; }
        /// <summary>Why, in whole sentences, the most important first. Empty if nobody knows any more.</summary>
        public IReadOnlyList<string> Reasons { get; }

        internal Grudge(Creature who, Creature whom, float opinion, string feeling, IReadOnlyList<string> reasons)
        { Who = who; Whom = whom; Opinion = opinion; Feeling = feeling; Reasons = reasons; }
    }

    /// <summary>Who leads a village and who would like to see them gone, or anyone else.</summary>
    public sealed class VillageGrudges
    {
        public Settlement Village { get; }
        public Creature? Leader { get; }
        /// <summary>How the people here rate each other as leaders, the best first. They choose when a season begins.</summary>
        public IReadOnlyList<Standing> Standings { get; }
        /// <summary>The grown-ups here who are fond of the leader, and those who are not.</summary>
        public int ForTheLeader { get; }
        public int AgainstTheLeader { get; }
        /// <summary>Between two people who live here. Whoever has something against the leader comes first, then the strongest feelings.</summary>
        public IReadOnlyList<Grudge> Inside { get; }
        /// <summary>What people here have against people elsewhere.</summary>
        public IReadOnlyList<Grudge> Outward { get; }
        /// <summary>What people elsewhere have against people here.</summary>
        public IReadOnlyList<Grudge> Inward { get; }
        /// <summary>What someone here does not know yet, and would not like.</summary>
        public IReadOnlyList<string> Secrets { get; }

        /// <summary>What people here have heard about people elsewhere, or about newcomers, and from whom. The latest first.</summary>
        public IReadOnlyList<string> Heard { get; }

        internal VillageGrudges(Settlement village, Creature? leader, IReadOnlyList<Standing> standings, int forTheLeader, int againstTheLeader,
            IReadOnlyList<Grudge> inside, IReadOnlyList<Grudge> outward, IReadOnlyList<Grudge> inward, IReadOnlyList<string> secrets, IReadOnlyList<string> heard)
        {
            Village = village; Leader = leader; Standings = standings; ForTheLeader = forTheLeader; AgainstTheLeader = againstTheLeader;
            Inside = inside; Outward = outward; Inward = inward; Secrets = secrets; Heard = heard;
        }
    }
}
