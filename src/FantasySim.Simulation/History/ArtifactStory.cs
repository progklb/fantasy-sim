using System.Collections.Generic;
using System.Linq;
using FantasySim.Core;

namespace FantasySim.Simulation.History
{
    /// <summary>Everything that is known about one treasure, from the day it was made to where it is now.</summary>
    public sealed class ArtifactStory
    {
        public int Id { get; }
        public string Name { get; }
        /// <summary>What it is, when it was made and what it can do, in a few sentences.</summary>
        public string Summary { get; }
        /// <summary>Everyone who had it, one after the other. Some come up more than once.</summary>
        public IReadOnlyList<ArtifactKeeper> Keepers { get; }
        /// <summary>Everything that happened around it, the oldest first.</summary>
        public IReadOnlyList<LifeEvent> Events { get; }
        /// <summary>The story in short: the few moments that matter most.</summary>
        public IReadOnlyList<LifeEvent> Highlights => Events.Where(e => e.IsHighlight).ToList();
        /// <summary>Where it is today, and who wants it.</summary>
        public IReadOnlyList<string> Now { get; }
        /// <summary>How good a story the highlights make. Only good for comparing treasures of the same world.</summary>
        public double Greatness { get; }

        internal ArtifactStory(int id, string name, string summary, IReadOnlyList<ArtifactKeeper> keepers, IReadOnlyList<LifeEvent> events, IReadOnlyList<string> now, double greatness)
        { Id = id; Name = name; Summary = summary; Keepers = keepers; Events = events; Now = now; Greatness = greatness; }
    }

    /// <summary>Someone who had a treasure for a while.</summary>
    public sealed class ArtifactKeeper
    {
        /// <summary>The person or beast that carried it, or none.</summary>
        public EntityId HolderId { get; }
        /// <summary>The village that kept it, or 0. If nobody had it, both are missing.</summary>
        public int VillageId { get; }
        /// <summary>The first year they had it, or null if the world was saved before this was written down.</summary>
        public int? FromYear { get; }
        /// <summary>The last year they had it, or null if they still do, or if that is not known.</summary>
        public int? ToYear { get; }
        /// <summary>Who it was, and how they died if they still had it then.</summary>
        public string Text { get; }

        internal ArtifactKeeper(EntityId holder, int village, int? from, int? to, string text) { HolderId = holder; VillageId = village; FromYear = from; ToYear = to; Text = text; }
    }
}
