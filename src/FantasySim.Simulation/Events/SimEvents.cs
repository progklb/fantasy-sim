using FantasySim.Core;
using FantasySim.Magic;
using FantasySim.Simulation.Creatures;
using FantasySim.World.Structures;
using Groundwork.Foundation;

namespace FantasySim.Simulation.Events
{
    /// <summary>Base for simulation events. All events are published on <see cref="Simulation.Events"/>.</summary>
    public abstract class SimEvent : ISimEvent
    {
        public long Tick { get; }
        protected SimEvent(long tick) { Tick = tick; }
    }

    public sealed class CreatureBornEvent : SimEvent
    {
        public Creature Child { get; }
        public Creature Mother { get; }
        public Creature? Father { get; }
        public CreatureBornEvent(long tick, Creature child, Creature mother, Creature? father) : base(tick)
        { Child = child; Mother = mother; Father = father; }
    }

    public sealed class CreatureDiedEvent : SimEvent
    {
        public Creature Creature { get; }
        public string Cause { get; }
        public Creature? Killer { get; }
        public CreatureDiedEvent(long tick, Creature creature, string cause, Creature? killer) : base(tick)
        { Creature = creature; Cause = cause; Killer = killer; }
    }

    public sealed class CreatureArrivedEvent : SimEvent
    {
        public Creature Creature { get; }
        public string How { get; }
        public CreatureArrivedEvent(long tick, Creature creature, string how) : base(tick) { Creature = creature; How = how; }
    }

    public sealed class PartnershipEvent : SimEvent
    {
        public Creature A { get; }
        public Creature B { get; }
        /// <summary>Where each of them lived until then, or 0.</summary>
        public int VillageOfA { get; }
        public int VillageOfB { get; }
        public PartnershipEvent(long tick, Creature a, Creature b, int villageOfA = 0, int villageOfB = 0) : base(tick) { A = a; B = b; VillageOfA = villageOfA; VillageOfB = villageOfB; }
    }

    public sealed class ConceptionEvent : SimEvent
    {
        public Creature Mother { get; }
        public Creature Father { get; }
        public ConceptionEvent(long tick, Creature mother, Creature father) : base(tick) { Mother = mother; Father = father; }
    }

    public sealed class AttackEvent : SimEvent
    {
        public Creature Attacker { get; }
        public Creature Defender { get; }
        public bool Hit { get; }
        public int Damage { get; }
        public string Verb { get; }
        public AttackEvent(long tick, Creature attacker, Creature defender, bool hit, int damage, string verb) : base(tick)
        { Attacker = attacker; Defender = defender; Hit = hit; Damage = damage; Verb = verb; }
    }

    public sealed class SpellCastEvent : SimEvent
    {
        public Creature Caster { get; }
        public SpellDefinition Spell { get; }
        public Creature? Target { get; }
        public GridPoint Location { get; }
        public CastOutcome Outcome { get; }
        public SpellCastEvent(long tick, Creature caster, SpellDefinition spell, Creature? target, GridPoint location, CastOutcome outcome) : base(tick)
        { Caster = caster; Spell = spell; Target = target; Location = location; Outcome = outcome; }
    }

    public sealed class StructureBuiltEvent : SimEvent
    {
        public Structure Structure { get; }
        public Creature Builder { get; }
        public StructureBuiltEvent(long tick, Structure structure, Creature builder) : base(tick) { Structure = structure; Builder = builder; }
    }

    public sealed class CallingEvent : SimEvent
    {
        public Creature Creature { get; }
        public Calling Calling { get; }
        /// <summary>True if they followed the example of those the village honours, rather than their own talents.</summary>
        public bool WasGuided { get; }
        public CallingEvent(long tick, Creature creature, Calling calling, bool wasGuided = false) : base(tick) { Creature = creature; Calling = calling; WasGuided = wasGuided; }
    }

    public sealed class LevelUpEvent : SimEvent
    {
        public Creature Creature { get; }
        public int Level { get; }
        public LevelUpEvent(long tick, Creature creature, int level) : base(tick) { Creature = creature; Level = level; }
    }

    public sealed class EpithetEvent : SimEvent
    {
        public Creature Creature { get; }
        public string Epithet { get; }
        public string Reason { get; }
        public EpithetEvent(long tick, Creature creature, string epithet, string reason) : base(tick)
        { Creature = creature; Epithet = epithet; Reason = reason; }
    }

    public sealed class SettlementFoundedEvent : SimEvent
    {
        public Social.Settlement Settlement { get; }
        public Creature? Founder { get; }
        public SettlementFoundedEvent(long tick, Social.Settlement settlement, Creature? founder) : base(tick)
        { Settlement = settlement; Founder = founder; }
    }

    public sealed class SettlementAbandonedEvent : SimEvent
    {
        public Social.Settlement Settlement { get; }
        public SettlementAbandonedEvent(long tick, Social.Settlement settlement) : base(tick) { Settlement = settlement; }
    }

    public sealed class LeaderChangedEvent : SimEvent
    {
        public Social.Settlement Settlement { get; }
        public Creature Leader { get; }
        /// <summary>Whoever led before, dead or alive. Null if this is the first leader.</summary>
        public Creature? Previous { get; }
        public LeaderChangedEvent(long tick, Social.Settlement settlement, Creature leader, Creature? previous = null) : base(tick)
        { Settlement = settlement; Leader = leader; Previous = previous; }
    }

    public sealed class ExtinctionEvent : SimEvent
    {
        public Species.SpeciesDefinition Species { get; }
        /// <summary>True if cousins of another kind live on.</summary>
        public bool HasKin { get; }
        public ExtinctionEvent(long tick, Species.SpeciesDefinition species, bool hasKin = false) : base(tick) { Species = species; HasKin = hasKin; }
    }

    public sealed class OutbreakEvent : SimEvent
    {
        public Creature PatientZero { get; }
        public OutbreakEvent(long tick, Creature patientZero) : base(tick) { PatientZero = patientZero; }
    }

    public sealed class DivineActEvent : SimEvent
    {
        public string Description { get; }
        public GridPoint? Location { get; }
        public DivineActEvent(long tick, string description, GridPoint? location) : base(tick) { Description = description; Location = location; }
    }

    public sealed class NewYearEvent : SimEvent
    {
        public int Year { get; }
        public NewYearEvent(long tick, int year) : base(tick) { Year = year; }
    }

    public sealed class SeasonChangedEvent : SimEvent
    {
        public Season Season { get; }
        public SeasonChangedEvent(long tick, Season season) : base(tick) { Season = season; }
    }
}
