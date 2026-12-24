using FantasySim.Legends;
using FantasySim.Simulation.Creatures;
using Groundwork.Foundation;

namespace FantasySim.Simulation.Events
{
    public enum ArtifactChange { Made, Inherited, Looted, Stolen, Given, Enshrined, Lost, Buried, Found, Returned, Broken }

    /// <summary>A named thing was made or changed hands.</summary>
    public sealed class ArtifactEvent : SimEvent
    {
        public ArtifactChange Change { get; }
        public Artifact Artifact { get; }
        /// <summary>Whoever has it now, if anyone.</summary>
        public Creature? Bearer { get; }
        /// <summary>What happened, as a sentence without the full stop.</summary>
        public string Story { get; }
        public GridPoint Location { get; }
        /// <summary>Whoever had it before, if anyone.</summary>
        public Creature? Former { get; }
        public ArtifactEvent(long tick, ArtifactChange change, Artifact artifact, Creature? bearer, string story, GridPoint location, Creature? former = null) : base(tick)
        { Former = former; Change = change; Artifact = artifact; Bearer = bearer; Story = story; Location = location; }
    }

    /// <summary>Someone set out to find a lost artifact.</summary>
    public sealed class QuestBegunEvent : SimEvent
    {
        public Creature Hero { get; }
        public Artifact Artifact { get; }
        /// <summary>The beast that guards it, if any.</summary>
        public Creature? Guardian { get; }
        public QuestBegunEvent(long tick, Creature hero, Artifact artifact, Creature? guardian) : base(tick) { Hero = hero; Artifact = artifact; Guardian = guardian; }
    }

    /// <summary>Someone set out to steal an artifact from another village, or to steal it back.</summary>
    public sealed class HeistPlannedEvent : SimEvent
    {
        public Creature Thief { get; }
        public Artifact Artifact { get; }
        public Social.Settlement Target { get; }
        /// <summary>True if the thief's own village claims it.</summary>
        public bool IsReclaiming { get; }
        public HeistPlannedEvent(long tick, Creature thief, Artifact artifact, Social.Settlement target, bool reclaiming) : base(tick)
        { Thief = thief; Artifact = artifact; Target = target; IsReclaiming = reclaiming; }
    }

    /// <summary>A tale has reached so many villages that everyone knows it.</summary>
    public sealed class LegendBornEvent : SimEvent
    {
        public Tale Tale { get; }
        public LegendBornEvent(long tick, Tale tale) : base(tick) { Tale = tale; }
    }

    /// <summary>A tale has drifted far from what really happened.</summary>
    public sealed class TaleGrewEvent : SimEvent
    {
        public Tale Tale { get; }
        public Social.Settlement Settlement { get; }
        public TaleGrewEvent(long tick, Tale tale, Social.Settlement settlement) : base(tick) { Tale = tale; Settlement = settlement; }
    }

    /// <summary>A teller gave the wrong reason for a deed, and people believed it.</summary>
    public sealed class TaleTwistedEvent : SimEvent
    {
        public Tale Tale { get; }
        public Social.Settlement Settlement { get; }
        public Creature Teller { get; }
        /// <summary>Whoever took it badly: the hero, their family, or someone who envies them. Null if nobody did.</summary>
        public Creature? Upset { get; }
        /// <summary>True if the hero now looks worse than they deserve, false if better.</summary>
        public bool Shamed { get; }
        public TaleTwistedEvent(long tick, Tale tale, Social.Settlement settlement, Creature teller, Creature? upset, bool shamed) : base(tick)
        { Tale = tale; Settlement = settlement; Teller = teller; Upset = upset; Shamed = shamed; }
    }

    /// <summary>People have noticed what the magic in an artifact does.</summary>
    public sealed class MagicRevealedEvent : SimEvent
    {
        public Artifact Artifact { get; }
        public Creature? Bearer { get; }
        /// <summary>How it showed, as a sentence without the full stop.</summary>
        public string Story { get; }
        public GridPoint Location { get; }
        public MagicRevealedEvent(long tick, Artifact artifact, Creature? bearer, string story, GridPoint location) : base(tick)
        { Artifact = artifact; Bearer = bearer; Story = story; Location = location; }
    }

    /// <summary>The magic in an artifact changed something in someone's life.</summary>
    public sealed class MagicMomentEvent : SimEvent
    {
        public Artifact Artifact { get; }
        public Creature Bearer { get; }
        /// <summary>What happened, as a sentence without the full stop.</summary>
        public string Story { get; }
        /// <summary>2 = notable, 3 = legendary.</summary>
        public int Importance { get; }
        public GridPoint Location { get; }
        public MagicMomentEvent(long tick, Artifact artifact, Creature bearer, string story, int importance, GridPoint location) : base(tick)
        { Artifact = artifact; Bearer = bearer; Story = story; Importance = importance; Location = location; }
    }

    /// <summary>An artifact's hold on someone's mind grew, or drove them to do something.</summary>
    public sealed class MadnessEvent : SimEvent
    {
        public Creature Creature { get; }
        public Artifact Artifact { get; }
        /// <summary>What they did, as a sentence without the full stop.</summary>
        public string Story { get; }
        /// <summary>1 for a strange habit, 2 for losing their mind, 3 for what they did because of it.</summary>
        public int Stage { get; }
        /// <summary>Whoever they killed, if anyone, and all that person had done to deserve it, for example "had only admired Oathbite".</summary>
        public Creature? Victim { get; }
        public string? Offence { get; }
        public MadnessEvent(long tick, Creature creature, Artifact artifact, string story, int stage, Creature? victim = null, string? offence = null) : base(tick)
        { Creature = creature; Artifact = artifact; Story = story; Stage = stage; Victim = victim; Offence = offence; }
    }
}
