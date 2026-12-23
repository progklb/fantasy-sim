using System.Collections.Generic;
using FantasySim.Core;
using FantasySim.Simulation.Creatures;
using Groundwork.Foundation;

namespace FantasySim.Simulation.Events
{
    /// <summary>A person gave birth. There is one <see cref="CreatureBornEvent"/> for each child as well.</summary>
    public sealed class BirthEvent : SimEvent
    {
        public Creature Mother { get; }
        /// <summary>Whoever will raise the children with her, as far as people know. Not always their father.</summary>
        public Creature? Raiser { get; }
        public Creature? Father { get; }
        public IReadOnlyList<Creature> Children { get; }
        /// <summary>The dead relative that the first of the children is named after, if any.</summary>
        public Creature? NamedAfter { get; }
        public BirthEvent(long tick, Creature mother, Creature? raiser, Creature? father, IReadOnlyList<Creature> children, Creature? namedAfter) : base(tick)
        { Mother = mother; Raiser = raiser; Father = father; Children = children; NamedAfter = namedAfter; }
    }

    /// <summary>Something happened in a family that people will remember.</summary>
    public sealed class FamilyMomentEvent : SimEvent
    {
        /// <summary>Which moment it was, for example "vow" or "estranged".</summary>
        public string Key { get; }
        public Creature Person { get; }
        /// <summary>What happened, as a sentence without the full stop.</summary>
        public string Story { get; }
        /// <summary>2 = notable, 3 = legendary.</summary>
        public int Importance { get; }
        public GridPoint Location { get; }
        public FamilyMomentEvent(long tick, string key, Creature person, string story, int importance, GridPoint location) : base(tick)
        { Key = key; Person = person; Story = story; Importance = importance; Location = location; }
    }
}
