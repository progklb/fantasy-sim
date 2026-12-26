using FantasySim.Simulation.Creatures;
using FantasySim.Simulation.Rumours;
using FantasySim.Simulation.Social;

namespace FantasySim.Simulation.Events
{
    public enum RumourOutcome
    {
        /// <summary>People think less of a neighbour now.</summary>
        Mistrusted,
        /// <summary>People think less of whoever leads them now.</summary>
        LeaderMistrusted,
        /// <summary>A neighbour had to leave.</summary>
        SentAway,
        /// <summary>The leader could have sent a neighbour away, and did not.</summary>
        Spared,
        /// <summary>Someone wanted to live there, and nobody would have them.</summary>
        TurnedAway,
        /// <summary>Someone came to live there, and was known already.</summary>
        Welcomed,
        /// <summary>Somebody learned who had killed one of their family.</summary>
        KinLearned,
        /// <summary>People think less of a whole village now, because of whoever leads it.</summary>
        VillageMistrusted,
        /// <summary>People learned that they had blamed the wrong person.</summary>
        PutRight,
    }

    /// <summary>What people had heard about someone changed something.</summary>
    public sealed class RumourEvent : SimEvent
    {
        public RumourOutcome Outcome { get; }
        public Settlement Village { get; }
        public Creature Person { get; }
        /// <summary>What they had heard. In case of <see cref="RumourOutcome.PutRight"/>, as they know it now.</summary>
        public Hearsay Heard { get; }
        /// <summary>Something else they heard about the same person at the same time, if anything.</summary>
        public Hearsay? Also { get; internal set; }
        /// <summary>Whoever brought the news just now, if anyone.</summary>
        public Creature? Teller { get; }
        /// <summary>Someone in the village who had known all along and kept quiet, if anyone did.</summary>
        public Creature? Silent { get; internal set; }
        /// <summary>In case of <see cref="RumourOutcome.KinLearned"/>, whoever learned it.</summary>
        public Creature? Mourner { get; internal set; }
        /// <summary>In case of <see cref="RumourOutcome.VillageMistrusted"/>, the village that the person leads.</summary>
        public Settlement? Theirs { get; internal set; }
        /// <summary>Where the person lives from now on, if that has changed. Null if they have nowhere to go.</summary>
        public Settlement? Refuge { get; internal set; }
        /// <summary>True if the person had to suffer for it before it was put right.</summary>
        public bool HadToGo { get; internal set; }

        public RumourEvent(long tick, RumourOutcome outcome, Settlement village, Creature person, Hearsay heard, Creature? teller = null) : base(tick)
        { Outcome = outcome; Village = village; Person = person; Heard = heard; Teller = teller; }
    }
}
