using System.Collections.Generic;
using FantasySim.Economy;
using Groundwork.Foundation;

namespace FantasySim.Simulation.Trade
{
    /// <summary>A kind of work worth doing today, and where to do it.</summary>
    public sealed class Job
    {
        public LivelihoodInfo Info { get; }
        /// <summary>What an hour of it is worth to the village.</summary>
        public float Worth { get; internal set; }
        internal List<GridPoint> Sites { get; } = new List<GridPoint>();
        internal Job(LivelihoodInfo info) { Info = info; }
    }

    /// <summary>The working life of one village: its common store, its crafts and the work that needs doing.</summary>
    public sealed class VillageEconomy
    {
        public int VillageId { get; }
        /// <summary>The common store and its prices. Food is kept in people's larders and only counted here.</summary>
        public Market Market { get; } = new Market(StandardGoods.All);
        /// <summary>The good it is known for, or null.</summary>
        public Good? Speciality { get; internal set; }
        /// <summary>Today's work, most worthwhile first.</summary>
        public IReadOnlyList<Job> Jobs => JobList;
        internal List<Job> JobList { get; } = new List<Job>();
        /// <summary>0..1, how many of its workers have proper tools.</summary>
        public float Outfitting { get; internal set; }
        /// <summary>0..1, how many of its people have warm clothes.</summary>
        public float Clothing { get; internal set; }
        /// <summary>Caravans it has sent out that came home again.</summary>
        public int CaravansHome { get; internal set; }

        internal long SurveyedTick { get; set; } = long.MinValue / 2;
        internal Dictionary<LivelihoodInfo, List<GridPoint>> Sites { get; } = new Dictionary<LivelihoodInfo, List<GridPoint>>();
        internal Dictionary<Good, int> ScarceDays { get; } = new Dictionary<Good, int>();
        internal Dictionary<Good, long> LastShortage { get; } = new Dictionary<Good, long>();
        internal long NextCaravanTick { get; set; }

        /// <summary>How much more people get done with good tools in their hands.</summary>
        public float ToolBonus => 1f + 0.3f * Outfitting;

        internal VillageEconomy(int villageId) { VillageId = villageId; }
    }
}
