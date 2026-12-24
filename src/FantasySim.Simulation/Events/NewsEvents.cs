using FantasySim.Core;
using FantasySim.Simulation.Creatures;
using FantasySim.Simulation.Social;
using Groundwork.Foundation;

namespace FantasySim.Simulation.Events
{
    /// <summary>Something worth writing down that has no event of its own.</summary>
    public sealed class NewsEvent : SimEvent
    {
        /// <summary>What happened, as a whole sentence.</summary>
        public string Text { get; }
        /// <summary>1 = everyday, 2 = notable, 3 = legendary.</summary>
        public int Importance { get; }
        public GridPoint Place { get; }
        public NewsEvent(long tick, string text, int importance, GridPoint place) : base(tick) { Text = text; Importance = importance; Place = place; }
    }

    /// <summary>Someone was caught taking food from a larder.</summary>
    public sealed class LarderTheftEvent : SimEvent
    {
        public Creature Thief { get; }
        /// <summary>What happened, as a whole sentence.</summary>
        public string Story { get; }
        /// <summary>The village that the larder is in, if any.</summary>
        public Settlement? Village { get; }
        public LarderTheftEvent(long tick, Creature thief, string story, Settlement? village = null) : base(tick) { Thief = thief; Story = story; Village = village; }
    }

    /// <summary>Someone was seen eating what their village holds sacred.</summary>
    public sealed class TabooBrokenEvent : SimEvent
    {
        public Creature Eater { get; }
        public Settlement Village { get; }
        /// <summary>The animal, for example "deer".</summary>
        public string Animal { get; }
        public TabooBrokenEvent(long tick, Creature eater, Settlement village, string animal) : base(tick) { Eater = eater; Village = village; Animal = animal; }
    }
}
