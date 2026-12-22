using FantasySim.Core;

namespace FantasySim.Beliefs
{
    public enum Stance { Worship, Defiance }

    /// <summary>A movement gathered around a prophet, for or against the gods.</summary>
    public sealed class Cult
    {
        public int Id { get; }
        public string Name { get; }
        public Stance Stance { get; }
        /// <summary>The sign that inspired it, e.g. "the falling star".</summary>
        public string Symbol { get; }
        /// <summary>A custom every member is taught.</summary>
        public Custom Tenet { get; }
        public long FoundedTick { get; }
        public EntityId FounderId { get; }
        /// <summary>The current prophet. None once the last one has died without a successor.</summary>
        public EntityId ProphetId { get; set; }
        public int Members { get; set; }
        public int PeakMembers { get; set; }
        public bool IsForgotten { get; set; }

        public Cult(int id, string name, Stance stance, string symbol, Custom tenet, long tick, EntityId founder)
        {
            Id = id; Name = name; Stance = stance; Symbol = symbol; Tenet = tenet; FoundedTick = tick;
            FounderId = founder; ProphetId = founder;
        }

        /// <summary>Whether a person's own feelings fit this cult.</summary>
        public bool Appeals(Belief belief, float threshold = 0.15f)
            => (Stance == Stance.Worship ? belief.Worship : belief.Defiance) >= threshold;

        public override string ToString() => Name;
    }
}
