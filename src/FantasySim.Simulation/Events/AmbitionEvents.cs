using FantasySim.Simulation.Ambitions;
using FantasySim.Simulation.Creatures;

namespace FantasySim.Simulation.Events
{
    /// <summary>Someone knows what they want from life.</summary>
    public sealed class AmbitionFormedEvent : SimEvent
    {
        public Creature Person { get; }
        public Ambition Ambition { get; }
        public AmbitionFormedEvent(long tick, Creature person, Ambition ambition) : base(tick) { Person = person; Ambition = ambition; }
    }

    /// <summary>Someone has begun a step of their plan, or it has worked, or it has not. See <see cref="PlanStep.State"/>.</summary>
    public sealed class PlanStepEvent : SimEvent
    {
        public Creature Person { get; }
        public Ambition Ambition { get; }
        public PlanStep Step { get; }
        /// <summary>The person or beast it is about, if any.</summary>
        public Creature? Other { get; }
        public PlanStepEvent(long tick, Creature person, Ambition ambition, PlanStep step, Creature? other) : base(tick)
        { Person = person; Ambition = ambition; Step = step; Other = other; }
    }

    /// <summary>Someone has what they wanted, or has given it up, or has died.</summary>
    public sealed class AmbitionEndedEvent : SimEvent
    {
        public Creature Person { get; }
        public Ambition Ambition { get; }
        public AmbitionEndedEvent(long tick, Creature person, Ambition ambition) : base(tick) { Person = person; Ambition = ambition; }
    }
}
