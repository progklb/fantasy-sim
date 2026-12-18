using System.Collections.Generic;
using FantasySim.Needs;
using FantasySim.Simulation.Creatures;
using FantasySim.Simulation.Social;
using FantasySim.Simulation.Species;

namespace FantasySim.Simulation.Behaviours
{
    /// <summary>What a creature can currently sense. Refreshed at most once per tick, lazily.</summary>
    public sealed class Perception
    {
        internal long Tick = -1;
        public List<Creature> Nearby { get; } = new List<Creature>();
        public Creature? Threat { get; private set; }
        public float ThreatLevel { get; private set; }
        public int Radius { get; private set; }

        internal void Refresh(Simulation sim, Creature self)
        {
            Tick = sim.Clock.Tick;
            float r = self.PerceptionRadius * sim.World.Weather.Visibility;
            bool dark = sim.Clock.Daylight < 0.2f;
            if (dark && !self.Species.Has(Trait.Darkvision)) r *= 0.6f;
            if (self.IsSleeping) r *= 0.4f;
            Radius = System.Math.Max(2, (int)r);
            sim.Creatures.Near(self.Position, Radius, Nearby, self);

            Threat = null;
            ThreatLevel = 0f;
            foreach (var other in Nearby)
            {
                float t = Disposition.ThreatFrom(sim, self, other);
                if (t <= 0f) continue;
                // Closer threats matter more.
                float d = self.Position.StepsTo(other.Position);
                t *= 1f - d / (Radius + 2f) * 0.5f;
                if (t > ThreatLevel) { ThreatLevel = t; Threat = other; }
            }

            var safety = self.Needs.TryGet(StandardNeeds.Safety);
            if (safety != null && ThreatLevel > 0.15f)
            {
                float target = 1f - System.Math.Min(1f, ThreatLevel);
                if (safety.Satisfaction > target) safety.Set(target);
                if (Threat != null) self.Memory.Remember(MemoryKind.Danger, Threat.Position, sim.Clock.Tick);
            }
        }
    }
}
