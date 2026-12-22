using FantasySim.Beliefs;
using FantasySim.Simulation.Creatures;
using FantasySim.Simulation.Social;

namespace FantasySim.Simulation.Events
{
    /// <summary>A village took up a tradition, or let one die out.</summary>
    public sealed class TraditionEvent : SimEvent
    {
        public Settlement Settlement { get; }
        public Tradition Tradition { get; }
        public bool Adopted { get; }
        public TraditionEvent(long tick, Settlement settlement, Tradition tradition, bool adopted) : base(tick)
        { Settlement = settlement; Tradition = tradition; Adopted = adopted; }
    }

    public sealed class RiteHeldEvent : SimEvent
    {
        public Settlement Settlement { get; }
        public Gathering Gathering { get; }
        public RiteHeldEvent(long tick, Settlement settlement, Gathering gathering) : base(tick) { Settlement = settlement; Gathering = gathering; }
    }

    public sealed class CultFoundedEvent : SimEvent
    {
        public Cult Cult { get; }
        public Creature Prophet { get; }
        public CultFoundedEvent(long tick, Cult cult, Creature prophet) : base(tick) { Cult = cult; Prophet = prophet; }
    }

    /// <summary>A prophet died and someone took up the message.</summary>
    public sealed class ProphetSucceededEvent : SimEvent
    {
        public Cult Cult { get; }
        public Creature Successor { get; }
        public ProphetSucceededEvent(long tick, Cult cult, Creature successor) : base(tick) { Cult = cult; Successor = successor; }
    }

    /// <summary>The last follower of a cult is gone.</summary>
    public sealed class CultForgottenEvent : SimEvent
    {
        public Cult Cult { get; }
        public CultForgottenEvent(long tick, Cult cult) : base(tick) { Cult = cult; }
    }

    public enum PrayerOutcome { Asked, AnsweredByGods, AnsweredByChance, Unanswered }

    public sealed class PrayerEvent : SimEvent
    {
        public Prayer Prayer { get; }
        public Settlement Settlement { get; }
        public PrayerOutcome Outcome { get; }
        public PrayerEvent(long tick, Prayer prayer, Settlement settlement, PrayerOutcome outcome) : base(tick)
        { Prayer = prayer; Settlement = settlement; Outcome = outcome; }
    }

    /// <summary>Unbelievers walked out of a devout village to live without gods (or the reverse).</summary>
    public sealed class SchismEvent : SimEvent
    {
        public Settlement From { get; }
        public Settlement To { get; }
        public Cult Cult { get; }
        public int People { get; }
        public SchismEvent(long tick, Settlement from, Settlement to, Cult cult, int people) : base(tick)
        { From = from; To = to; Cult = cult; People = people; }
    }
}
