using FantasySim.Simulation.Species;
using FantasySim.World.Generation;

namespace FantasySim.Simulation
{
    /// <summary>Everything needed to create a world. The same config and seed always produce the same history.</summary>
    public sealed class SimulationConfig
    {
        public int Seed { get; set; } = 12345;
        public WorldGenSettings World { get; set; } = new WorldGenSettings();

        /// <summary>Which systems take part. The world runs without any of them, and leaves out those that miss something they need.</summary>
        public WorldSystems Systems { get; set; } = WorldSystems.All;

        /// <summary>Days in each season; four seasons make a year. Short years let generations turn over quickly.</summary>
        public int DaysPerSeason { get; set; } = 7;

        /// <summary>The bestiary. Defaults to the classic fantasy catalog.</summary>
        public SpeciesCatalog? Species { get; set; }

        /// <summary>The numbers worth turning, by system. <see cref="SettingsFile"/> writes and reads them, and the systems with them.</summary>
        public WorldTuning Tuning { get; set; } = new WorldTuning();

        /// <summary>Lets the chronicle say what fights between people were about. This only changes what is told: the world goes the same way without it.</summary>
        public bool ExplainFights { get; set; } = true;

        /// <summary>Lets the chronicle say why people became allies or partners, stole, left or took up a calling. This, too, only changes what is told.</summary>
        public bool ExplainMotives { get; set; } = true;

        /// <summary>Number of chronicle entries kept in memory (older ones are dropped).</summary>
        public int ChronicleCapacity { get; set; } = 20000;

        public static SimulationConfig Default(int seed = 12345) => new SimulationConfig { Seed = seed };
    }
}
