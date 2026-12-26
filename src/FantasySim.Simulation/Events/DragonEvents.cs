using System.Collections.Generic;
using FantasySim.Simulation.Creatures;
using FantasySim.Simulation.Dragons;
using FantasySim.Simulation.Social;

namespace FantasySim.Simulation.Events
{
    public enum DragonChange
    {
        /// <summary>It has woken up.</summary>
        Woke,
        /// <summary>It has been to a village.</summary>
        Raided,
        /// <summary>A village has paid it to stay away.</summary>
        Paid,
        /// <summary>It has gone back to sleep.</summary>
        Slept,
        /// <summary>It is dead, and somebody has divided its gold.</summary>
        HoardShared, HoardKept,
        /// <summary>A thief went to its lair and came away with nothing.</summary>
        CaughtThief,
    }

    /// <summary>A turn in the story of a dragon.</summary>
    public sealed class DragonEvent : SimEvent
    {
        public DragonChange Change { get; }
        public Creature Dragon { get; }
        public Terror Terror { get; }
        public Settlement? Village { get; internal set; }
        /// <summary>The thief who woke it, the leader who paid it, or whoever divided its gold.</summary>
        public Creature? Person { get; internal set; }
        public DragonRaid? Raid { get; internal set; }
        /// <summary>The treasure that was stolen or paid, or 0 if it was food.</summary>
        public int ArtifactId { get; internal set; }
        /// <summary>The other villages it had been to.</summary>
        public IReadOnlyList<Settlement> Others { get; internal set; } = new Settlement[0];

        internal DragonEvent(long tick, DragonChange change, Creature dragon, Terror terror) : base(tick) { Change = change; Dragon = dragon; Terror = terror; }
    }
}
