using FantasySim.Simulation.Lineages;
using FantasySim.Simulation.Social;
using FantasySim.Simulation.Species;

namespace FantasySim.Simulation.Events
{
    /// <summary>Part of a species has become so different that it counts as a kind of its own.</summary>
    public sealed class KindAroseEvent : SimEvent
    {
        public SpeciesDefinition Kind { get; }
        /// <summary>What made them different.</summary>
        public LandShape Shape { get; }
        /// <summary>The village where it happened, or null for beasts.</summary>
        public Settlement? Homeland { get; }
        public int Members { get; }
        public KindAroseEvent(long tick, SpeciesDefinition kind, LandShape shape, Settlement? homeland, int members) : base(tick)
        { Kind = kind; Shape = shape; Homeland = homeland; Members = members; }
    }
}
