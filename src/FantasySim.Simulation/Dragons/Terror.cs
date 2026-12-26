using System.Collections.Generic;
using System.Linq;
using FantasySim.Core;
using Groundwork.Foundation;

namespace FantasySim.Simulation.Dragons
{
    /// <summary>Why a dragon woke up.</summary>
    public enum WakeReason
    {
        /// <summary>It had slept long enough.</summary>
        Hunger,
        /// <summary>Somebody took a treasure from its hoard.</summary>
        Theft,
        /// <summary>Somebody disturbed it: a thief who was not quiet enough, or whoever struck it in its sleep.</summary>
        Disturbed,
    }

    public enum DragonPhase { Asleep, InLair, FlyingOut, Raiding, FlyingHome }

    /// <summary>One night on which a dragon came to a village.</summary>
    public sealed class DragonRaid
    {
        private readonly List<EntityId> _dead = new List<EntityId>();
        private readonly List<EntityId> _homeless = new List<EntityId>();

        public int VillageId { get; }
        public long Tick { get; }
        /// <summary>How many times it had been there before.</summary>
        public int Earlier { get; internal set; }
        public int HousesBurned { get; internal set; }
        /// <summary>The part of the village's food that it took, from 0 to 1.</summary>
        public float FoodTaken { get; internal set; }
        /// <summary>The treasure it took, or 0.</summary>
        public int ArtifactId { get; internal set; }
        /// <summary>True if it left because it was hurt.</summary>
        public bool WasDrivenOff { get; internal set; }
        /// <summary>The village that had paid the dragon to leave it alone, if that is why it came here. 0 if not.</summary>
        public int PaidById { get; internal set; }
        /// <summary>The thief from this village whom the people here blame for it.</summary>
        public EntityId BlamedId { get; internal set; }
        public IReadOnlyList<EntityId> Dead => _dead;
        /// <summary>Those whose houses it burned down.</summary>
        public IReadOnlyList<EntityId> Homeless => _homeless;

        internal DragonRaid(int village, long tick) { VillageId = village; Tick = tick; }
        internal void Killed(EntityId who) => _dead.Add(who);
        internal void Burned(EntityId owner) { HousesBurned++; if (!owner.IsNone && !_homeless.Contains(owner)) _homeless.Add(owner); }
    }

    /// <summary>What a dragon is up to, and everything it has done.</summary>
    public sealed class Terror
    {
        private readonly List<DragonRaid> _raids = new List<DragonRaid>();
        /// <summary>Whoever stole from it, or tried to. It goes to their village next.</summary>
        internal EntityId ThiefId { get; set; }
        /// <summary>Until when it leaves a village alone, because it was paid to.</summary>
        internal OrderedMap<int, long> Spared { get; } = new OrderedMap<int, long>();

        public EntityId DragonId { get; }
        public GridPoint Lair { get; }
        /// <summary>The one place where a blade gets through. Which one it is only matters for the story.</summary>
        public int WeakSpot { get; }
        public DragonPhase Phase { get; internal set; }
        public bool IsAwake => Phase != DragonPhase.Asleep;
        /// <summary>True if it has ever been awake, so that people know about it.</summary>
        public bool WasSeen { get; internal set; }
        /// <summary>When it last woke up, or fell asleep.</summary>
        public long Since { get; internal set; }
        public WakeReason Reason { get; internal set; }
        /// <summary>Whoever woke it, if anyone.</summary>
        public EntityId WokenBy { get; internal set; }
        /// <summary>The village it is flying to or burning, or 0.</summary>
        public int TargetId { get; internal set; }
        /// <summary>How many raids it takes until it has had enough.</summary>
        public int Appetite { get; internal set; }
        public IReadOnlyList<DragonRaid> Raids => _raids;
        /// <summary>The raids since it last woke up.</summary>
        public IEnumerable<DragonRaid> RaidsNow => _raids.Where(r => r.Tick >= Since);

        /// <summary>When it next leaves its lair, or notices that something is gone.</summary>
        internal long NextTick { get; set; }
        internal long PhaseSince { get; set; }
        /// <summary>The raid that is going on now.</summary>
        internal DragonRaid? Current { get; set; }
        /// <summary>The house it is after.</summary>
        internal GridPoint? Aim { get; set; }

        internal Terror(EntityId dragon, GridPoint lair, int weakSpot, long since) { DragonId = dragon; Lair = lair; WeakSpot = weakSpot; Since = since; }
        internal void Add(DragonRaid raid) => _raids.Add(raid);
        /// <summary>How many people it has killed, in its raids and in its lair.</summary>
        public int Toll { get; internal set; }
    }
}
