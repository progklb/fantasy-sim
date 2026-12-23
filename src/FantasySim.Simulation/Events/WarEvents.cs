using System.Collections.Generic;
using FantasySim.Diplomacy;
using FantasySim.Simulation.Creatures;
using FantasySim.Simulation.Lore;
using FantasySim.Simulation.Social;
using Groundwork.Foundation;

namespace FantasySim.Simulation.Events
{
    public enum PactChange { Allied, AllyForsaken, TributeAccepted, TributeRefused, TributeEnded }

    /// <summary>A peaceful (or at least bloodless) change between two villages. The actor made the move.</summary>
    public sealed class PactEvent : SimEvent
    {
        public PactChange Change { get; }
        public Settlement Actor { get; }
        public Settlement Other { get; }
        public Creature Leader { get; }
        public PactEvent(long tick, PactChange change, Settlement actor, Settlement other, Creature leader) : base(tick)
        { Change = change; Actor = actor; Other = other; Leader = leader; }
    }

    public sealed class WarDeclaredEvent : SimEvent
    {
        public War War { get; }
        public Settlement Attacker { get; }
        public Settlement Defender { get; }
        public Creature Leader { get; }
        public WarDeclaredEvent(long tick, War war, Settlement attacker, Settlement defender, Creature leader) : base(tick)
        { War = war; Attacker = attacker; Defender = defender; Leader = leader; }
    }

    /// <summary>A village entered a war for the sake of a friend.</summary>
    public sealed class WarJoinedEvent : SimEvent
    {
        public War War { get; }
        public Settlement Helper { get; }
        public Settlement Enemy { get; }
        public Settlement Friend { get; }
        public WarJoinedEvent(long tick, War war, Settlement helper, Settlement enemy, Settlement friend) : base(tick)
        { War = war; Helper = helper; Enemy = enemy; Friend = friend; }
    }

    public sealed class WarbandMarchedEvent : SimEvent
    {
        public Warband Band { get; }
        public Settlement From { get; }
        public Settlement To { get; }
        public Creature Captain { get; }
        public WarbandMarchedEvent(long tick, Warband band, Settlement from, Settlement to, Creature captain) : base(tick)
        { Band = band; From = from; To = to; Captain = captain; }
    }

    /// <summary>A warband has reached the village it came for, and the first blow is about to fall.</summary>
    public sealed class BattleBeganEvent : SimEvent
    {
        public Warband Band { get; }
        public Settlement Attacker { get; }
        public Settlement Defender { get; }
        public IReadOnlyList<Creature> Raiders { get; }
        /// <summary>Everyone in the village who could stand and fight, whether or not they will.</summary>
        public IReadOnlyList<Creature> Defenders { get; }
        public BattleBeganEvent(long tick, Warband band, Settlement attacker, Settlement defender, IReadOnlyList<Creature> raiders, IReadOnlyList<Creature> defenders) : base(tick)
        { Band = band; Attacker = attacker; Defender = defender; Raiders = raiders; Defenders = defenders; }
    }

    public sealed class BattleEvent : SimEvent
    {
        public Warband Band { get; }
        public Settlement Attacker { get; }
        public Settlement Defender { get; }
        public bool AttackersWon { get; }
        public BattleEvent(long tick, Warband band, Settlement attacker, Settlement defender, bool attackersWon) : base(tick)
        { Band = band; Attacker = attacker; Defender = defender; AttackersWon = attackersWon; }
    }

    /// <summary>The first of a warband are home again, or it has become clear that nobody will be.</summary>
    public sealed class WarbandHomeEvent : SimEvent
    {
        public Warband Band { get; }
        public Settlement Home { get; }
        public WarbandHomeEvent(long tick, Warband band, Settlement home) : base(tick) { Band = band; Home = home; }
    }

    /// <summary>Something happened in a war, or because of one, that people will remember.</summary>
    public sealed class WarMomentEvent : SimEvent
    {
        /// <summary>Which moment it was, for example "boots" or "battle".</summary>
        public string Key { get; }
        public Creature? Person { get; }
        /// <summary>What happened, as a sentence without the full stop.</summary>
        public string Story { get; }
        /// <summary>2 = notable, 3 = legendary.</summary>
        public int Importance { get; }
        public GridPoint Location { get; }
        /// <summary>The battle, if the moment tells how one went.</summary>
        internal BattleRecord? Battle { get; }
        public WarMomentEvent(long tick, string key, Creature? person, string story, int importance, GridPoint location) : this(tick, key, person, story, importance, location, null) { }
        internal WarMomentEvent(long tick, string key, Creature? person, string story, int importance, GridPoint location, BattleRecord? battle) : base(tick)
        { Key = key; Person = person; Story = story; Importance = importance; Location = location; Battle = battle; }
    }

    public sealed class PeaceEvent : SimEvent
    {
        public War War { get; }
        public Settlement Attacker { get; }
        public Settlement Defender { get; }
        public Settlement? Winner { get; }
        public bool WithTribute { get; }
        public PeaceEvent(long tick, War war, Settlement attacker, Settlement defender, Settlement? winner, bool withTribute) : base(tick)
        { War = war; Attacker = attacker; Defender = defender; Winner = winner; WithTribute = withTribute; }
    }
}
