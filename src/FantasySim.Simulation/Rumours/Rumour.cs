using FantasySim.Core;

namespace FantasySim.Simulation.Rumours
{
    public enum RumourKind
    {
        // What people hold against someone.
        /// <summary>They led the dead against a village.</summary>
        ArmyOfTheDead,
        /// <summary>They killed someone who had not attacked anybody.</summary>
        Killing,
        /// <summary>They stole a treasure.</summary>
        Theft,
        /// <summary>They robbed a caravan.</summary>
        Robbery,
        /// <summary>They went to war against a sworn ally.</summary>
        Betrayal,

        // What people think well of someone for.
        /// <summary>They killed a beast that everyone was afraid of.</summary>
        Beast,
        /// <summary>They brought food to a village that had none.</summary>
        Relief,
        /// <summary>They made peace between two villages.</summary>
        Peace,

        // What people elsewhere should know. Nobody is to blame for it.
        /// <summary>A village has nothing to eat.</summary>
        Famine,
        /// <summary>Two villages are at war.</summary>
        War,
        /// <summary>Someone has left their village and has no other.</summary>
        Homeless,
        /// <summary>A dragon has come to a village.</summary>
        Dragon,
    }

    /// <summary>Something that somebody really did, and that people talk about.</summary>
    public sealed class Rumour
    {
        public int Id { get; }
        public RumourKind Kind { get; }
        /// <summary>Whoever did it, or whom it is about. People may come to believe that it was someone else. None if it is about a whole village.</summary>
        public EntityId DoneBy { get; }
        /// <summary>The village it happened to, or where it was first told.</summary>
        public int VillageId { get; }
        /// <summary>The other village, if it is about two of them, or 0.</summary>
        public int OtherVillageId { get; internal set; }
        /// <summary>The person or beast it was done to, if any.</summary>
        public EntityId Victim { get; }
        /// <summary>The treasure it was about, or 0.</summary>
        public int ArtifactId { get; }
        public long Tick { get; }

        /// <summary>True if the victim lived in the village, and did not only die near it.</summary>
        public bool WasFromThere { get; internal set; } = true;

        internal Rumour(int id, RumourKind kind, EntityId doneBy, int village, long tick, EntityId victim, int artifact)
        { Id = id; Kind = kind; DoneBy = doneBy; VillageId = village; Tick = tick; Victim = victim; ArtifactId = artifact; }

        public bool IsBad => Kind < RumourKind.Beast;
        /// <summary>True for something that somebody did, for which people think better or worse of them.</summary>
        public bool IsDeed => Kind < RumourKind.Famine;
    }

    /// <summary>Why someone got the name wrong.</summary>
    public enum Mistake { None, SoundsAlike, SameFamily }

    /// <summary>A rumour as the people of one village know it.</summary>
    public sealed class Hearsay
    {
        public Rumour Rumour { get; }
        public int VillageId { get; }
        /// <summary>Who did it, as far as people here know.</summary>
        public EntityId Believed { get; internal set; }
        public Mistake Mistake { get; internal set; }
        /// <summary>Whoever told it here. None if people saw it for themselves, or have known it for as long as there has been a village.</summary>
        public EntityId TellerId { get; internal set; }
        /// <summary>The village the teller had it from, or 0.</summary>
        public int FromVillage { get; internal set; }
        /// <summary>How many times it has been passed on from one village to the next.</summary>
        public int TimesTold { get; internal set; }
        public long HeardTick { get; internal set; }
        /// <summary>True if the village has decided not to hold it against them.</summary>
        public bool IsForgiven { get; internal set; }

        /// <summary>True if they blame, or admire, the wrong person.</summary>
        public bool IsWrong => Believed != Rumour.DoneBy;
        /// <summary>True if somebody brought it here.</summary>
        public bool CameFromElsewhere => !TellerId.IsNone;

        internal Hearsay(Rumour rumour, int village, EntityId believed, long heard) { Rumour = rumour; VillageId = village; Believed = believed; HeardTick = heard; }
    }

    /// <summary>Someone who knew what a friend had done, and left it out.</summary>
    internal sealed class Silence
    {
        public EntityId Who { get; }
        public int RumourId { get; }
        public int VillageId { get; }
        public long Since { get; }
        public Silence(EntityId who, int rumour, int village, long since) { Who = who; RumourId = rumour; VillageId = village; Since = since; }
    }
}
