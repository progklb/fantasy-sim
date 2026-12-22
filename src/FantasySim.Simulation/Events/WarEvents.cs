using FantasySim.Diplomacy;
using FantasySim.Simulation.Creatures;
using FantasySim.Simulation.Social;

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

    public sealed class BattleEvent : SimEvent
    {
        public Warband Band { get; }
        public Settlement Attacker { get; }
        public Settlement Defender { get; }
        public bool AttackersWon { get; }
        public BattleEvent(long tick, Warband band, Settlement attacker, Settlement defender, bool attackersWon) : base(tick)
        { Band = band; Attacker = attacker; Defender = defender; AttackersWon = attackersWon; }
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
