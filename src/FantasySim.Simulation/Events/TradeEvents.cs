using System.Collections.Generic;
using FantasySim.Economy;
using FantasySim.Simulation.Creatures;
using FantasySim.Simulation.Social;
using FantasySim.Simulation.Trade;
using Groundwork.Foundation;

namespace FantasySim.Simulation.Events
{
    /// <summary>A village became known for something it makes.</summary>
    public sealed class SpecialityEvent : SimEvent
    {
        public Settlement Settlement { get; }
        public Good Good { get; }
        public SpecialityEvent(long tick, Settlement settlement, Good good) : base(tick) { Settlement = settlement; Good = good; }
    }

    /// <summary>A village has been without something it needs for days.</summary>
    public sealed class ShortageEvent : SimEvent
    {
        public Settlement Settlement { get; }
        public Good Good { get; }
        /// <summary>The price there now, as a multiple of what is normal.</summary>
        public float Dearness { get; }
        public ShortageEvent(long tick, Settlement settlement, Good good, float dearness) : base(tick)
        { Settlement = settlement; Good = good; Dearness = dearness; }
    }

    /// <summary>The miners of a village took the last ore out of a vein.</summary>
    public sealed class VeinExhaustedEvent : SimEvent
    {
        public Settlement Settlement { get; }
        public GridPoint Place { get; }
        public VeinExhaustedEvent(long tick, Settlement settlement, GridPoint place) : base(tick) { Settlement = settlement; Place = place; }
    }

    public sealed class CaravanDepartedEvent : SimEvent
    {
        public Caravan Caravan { get; }
        public Settlement Home { get; }
        public Settlement Host { get; }
        public Creature Master { get; }
        public CaravanDepartedEvent(long tick, Caravan caravan, Settlement home, Settlement host, Creature master) : base(tick)
        { Caravan = caravan; Home = home; Host = host; Master = master; }
    }

    /// <summary>A caravan reached its destination and goods changed hands.</summary>
    public sealed class CaravanTradedEvent : SimEvent
    {
        public Caravan Caravan { get; }
        public Settlement Home { get; }
        public Settlement Host { get; }
        public Creature Master { get; }
        public IReadOnlyList<Lot> Given { get; }
        public IReadOnlyList<Lot> Received { get; }
        /// <summary>True the first time these two villages trade.</summary>
        public bool IsFirst { get; }
        /// <summary>True if the hosts could not pay what the goods were worth.</summary>
        public bool ShortChanged { get; }
        public CaravanTradedEvent(long tick, Caravan caravan, Settlement home, Settlement host, Creature master, IReadOnlyList<Lot> given,
            IReadOnlyList<Lot> received, bool isFirst, bool shortChanged) : base(tick)
        { Caravan = caravan; Home = home; Host = host; Master = master; Given = given; Received = received; IsFirst = isFirst; ShortChanged = shortChanged; }
    }

    public sealed class CaravanReturnedEvent : SimEvent
    {
        public Caravan Caravan { get; }
        public Settlement Home { get; }
        public CaravanReturnedEvent(long tick, Caravan caravan, Settlement home) : base(tick) { Caravan = caravan; Home = home; }
    }

    /// <summary>Nobody from the caravan came back.</summary>
    public sealed class CaravanLostEvent : SimEvent
    {
        public Caravan Caravan { get; }
        public Settlement Home { get; }
        public Settlement? Host { get; }
        public CaravanLostEvent(long tick, Caravan caravan, Settlement home, Settlement? host) : base(tick) { Caravan = caravan; Home = home; Host = host; }
    }

    /// <summary>A path was walked so often that it became a road, or a road was forgotten.</summary>
    public sealed class RoadEvent : SimEvent
    {
        public TradeRoute Route { get; }
        public Settlement? A { get; }
        public Settlement? B { get; }
        public bool Opened { get; }
        public RoadEvent(long tick, TradeRoute route, Settlement? a, Settlement? b, bool opened) : base(tick) { Route = route; A = a; B = b; Opened = opened; }
    }

    public sealed class GangFormedEvent : SimEvent
    {
        public Gang Gang { get; }
        public Creature Leader { get; }
        /// <summary>The village most of them turned their backs on, if any.</summary>
        public Settlement? Origin { get; }
        public TradeRoute Route { get; }
        public GangFormedEvent(long tick, Gang gang, Creature leader, Settlement? origin, TradeRoute route) : base(tick)
        { Gang = gang; Leader = leader; Origin = origin; Route = route; }
    }

    /// <summary>Bandits stopped a caravan on the road.</summary>
    public sealed class RobberyEvent : SimEvent
    {
        public Gang Gang { get; }
        public Caravan Caravan { get; }
        public Settlement Home { get; }
        /// <summary>True if the bandits got what they came for.</summary>
        public bool Succeeded { get; }
        /// <summary>True if the caravan stood and fought.</summary>
        public bool Fought { get; }
        public int CaravanDead { get; }
        public int BanditDead { get; }
        public GridPoint Place { get; }
        public RobberyEvent(long tick, Gang gang, Caravan caravan, Settlement home, bool succeeded, bool fought, int caravanDead, int banditDead, GridPoint place) : base(tick)
        { Gang = gang; Caravan = caravan; Home = home; Succeeded = succeeded; Fought = fought; CaravanDead = caravanDead; BanditDead = banditDead; Place = place; }
    }

    public sealed class GangBrokenEvent : SimEvent
    {
        public Gang Gang { get; }
        /// <summary>True if they were beaten, false if they drifted apart.</summary>
        public bool Beaten { get; }
        public GangBrokenEvent(long tick, Gang gang, bool beaten) : base(tick) { Gang = gang; Beaten = beaten; }
    }

    /// <summary>Two villages fell out over something real.</summary>
    public sealed class QuarrelEvent : SimEvent
    {
        public Settlement A { get; }
        public Settlement B { get; }
        /// <summary>E.g. "the fishing waters near Oakreach".</summary>
        public string Cause { get; }
        /// <summary>A sentence saying what is behind it.</summary>
        public string Detail { get; }
        public GridPoint Place { get; }
        public QuarrelEvent(long tick, Settlement a, Settlement b, string cause, string detail, GridPoint place) : base(tick)
        { A = a; B = b; Cause = cause; Detail = detail; Place = place; }
    }
}
