using System.Collections.Generic;
using System.Linq;
using FantasySim.Beliefs;
using FantasySim.Core;
using FantasySim.World;
using FantasySim.World.Structures;
using Groundwork.Foundation;

namespace FantasySim.Simulation.Social
{
    /// <summary>An emergent village: a cluster of homes whose residents share an identity and a leader.</summary>
    public sealed class Settlement
    {
        public int Id { get; }
        public string Name { get; }
        public long FoundedTick { get; }
        public string SpeciesId { get; internal set; }
        public GridPoint Center { get; internal set; }
        public EntityId LeaderId { get; internal set; }
        public EntityId FounderId { get; }
        /// <summary>The village its founders set out from, or 0.</summary>
        public int ParentId { get; }
        public int Population { get; internal set; }
        public int PeakPopulation { get; internal set; }
        public float StoredFood { get; internal set; }
        /// <summary>For how many days in a row there has been next to nothing in the larders, and when that was last so for more than a day.</summary>
        public int HungryDays { get; internal set; }
        public long LastHungryTick { get; internal set; } = -1;
        public bool IsAbandoned { get; internal set; }

        /// <summary>The traditions its people hold in common.</summary>
        public FolkCulture Culture { get; } = new FolkCulture();
        /// <summary>The feasts that have been held here at least once.</summary>
        internal HashSet<string> FeastsHeld { get; } = new HashSet<string>();
        /// <summary>The rite planned or under way today, if any.</summary>
        public Gathering? Gathering { get; internal set; }
        /// <summary>What people here would pray for right now, or null if times are good.</summary>
        public PrayerKind? Trouble { get; internal set; }
        /// <summary>Average worship and defiance of the residents, each 0..1.</summary>
        public float Worship { get; internal set; }
        public float Defiance { get; internal set; }
        internal SeasonTally Tally { get; } = new SeasonTally();
        internal string? LastMeat { get; set; }
        internal Dictionary<PrayerKind, long> LastPlea { get; } = new Dictionary<PrayerKind, long>();
        internal string? LastSign { get; set; }
        internal long LastTabooScandal { get; set; } = -100000;
        /// <summary>Violent deaths, fading over the following days.</summary>
        internal float RecentlySlain { get; set; }

        internal List<EntityId> StructureIds { get; } = new List<EntityId>();

        public IReadOnlyList<EntityId> Structures => StructureIds;

        public Settlement(int id, string name, long tick, string speciesId, GridPoint center, EntityId founder, int parentId = 0)
        {
            Id = id; Name = name; FoundedTick = tick; SpeciesId = speciesId; Center = center; FounderId = founder; ParentId = parentId;
        }

        public bool Has(GameWorld world, StructureKind kind)
            => StructureIds.Any(id => world.Structures.Get(id)?.Kind == kind);

        public override string ToString() => Name;
    }
}
