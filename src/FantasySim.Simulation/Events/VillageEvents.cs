using FantasySim.Core;
using FantasySim.Simulation.Creatures;
using FantasySim.Simulation.Social;

namespace FantasySim.Simulation.Events
{
    /// <summary>Something happened in a village that its people will remember.</summary>
    public sealed class VillageMomentEvent : SimEvent
    {
        /// <summary>Which moment it was, for example "chosen" or "turned away".</summary>
        public string Key { get; }
        public Settlement Village { get; }
        public Creature Person { get; }
        /// <summary>What happened, as a sentence without the full stop.</summary>
        public string Story { get; }
        /// <summary>1 = everyday, 2 = notable, 3 = legendary.</summary>
        public int Importance { get; }
        /// <summary>The kind of chronicle line this belongs to, if it tells more about an event that is reported anyway, for example "RiteHeld".</summary>
        internal string? Topic { get; }
        /// <summary>True if it is added to that line, and does not take its place.</summary>
        internal bool IsAddition { get; }

        public VillageMomentEvent(long tick, string key, Settlement village, Creature person, string story, int importance) : this(tick, key, village, person, story, importance, null, false) { }

        internal VillageMomentEvent(long tick, string key, Settlement village, Creature person, string story, int importance, string? topic, bool isAddition) : base(tick)
        { Key = key; Village = village; Person = person; Story = story; Importance = importance; Topic = topic; IsAddition = isAddition; }
    }
}
