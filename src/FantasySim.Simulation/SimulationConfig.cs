using FantasySim.Simulation.Species;
using FantasySim.World.Generation;

namespace FantasySim.Simulation
{
    /// <summary>Everything needed to create a world. The same config and seed always produce the same history.</summary>
    public sealed class SimulationConfig
    {
        public int Seed { get; set; } = 12345;
        public WorldGenSettings World { get; set; } = new WorldGenSettings();

        /// <summary>Days in each season; four seasons make a year. Short years let generations turn over quickly.</summary>
        public int DaysPerSeason { get; set; } = 7;

        /// <summary>The bestiary. Defaults to the classic fantasy catalog.</summary>
        public SpeciesCatalog? Species { get; set; }

        /// <summary>Multiplies each species' initial population.</summary>
        public float PopulationScale { get; set; } = 1f;

        /// <summary>When a species dwindles below its minimum viable population, migrants may arrive from beyond the map.</summary>
        public bool EnableMigration { get; set; } = true;

        /// <summary>Chance per day that a plague breaks out somewhere crowded.</summary>
        public float PlagueChancePerDay { get; set; } = 0.004f;

        /// <summary>How strongly the land shapes the newborn. 0 keeps every species as it is, 1 lets a new people form within a few decades.</summary>
        public float EvolutionSpeed { get; set; } = 1f;

        /// <summary>Which story systems take part. Without them the world still runs, but people hold no family secrets, war debts or village grudges.</summary>
        public StorySystems Stories { get; set; } = StorySystems.All;

        /// <summary>Lets the chronicle say what fights between people were about. This only changes what is told: the world goes the same way without it.</summary>
        public bool ExplainFights { get; set; } = true;

        /// <summary>Lets the chronicle say why people became allies or partners, stole, left or took up a calling. This, too, only changes what is told.</summary>
        public bool ExplainMotives { get; set; } = true;

        /// <summary>Number of chronicle entries kept in memory (older ones are dropped).</summary>
        public int ChronicleCapacity { get; set; } = 20000;

        public static SimulationConfig Default(int seed = 12345) => new SimulationConfig { Seed = seed };
    }
}
