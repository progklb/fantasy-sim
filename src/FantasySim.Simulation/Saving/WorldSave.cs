using System;
using System.IO;
using System.Linq;
using System.Reflection;
using FantasySim.Beliefs;
using FantasySim.Core;
using FantasySim.Diplomacy;
using FantasySim.Economy;
using FantasySim.Evolution;
using FantasySim.Legends;
using FantasySim.Magic;
using FantasySim.Needs;
using FantasySim.Simulation.Species;
using FantasySim.Stats;
using FantasySim.World;
using Groundwork.Dice;
using Groundwork.Events;
using Groundwork.Foundation;
using Groundwork.Genetics;
using Groundwork.Names;
using Groundwork.Needs;
using Groundwork.Pathfinding;
using Groundwork.Saves;
using Groundwork.UtilityAI;

namespace FantasySim.Simulation.Saving
{
    /// <summary>
    /// Turns a whole world into a save and back. A loaded world carries on exactly as the original would have. Whoever was
    /// listening to the original's events has to subscribe to the loaded world again.
    /// </summary>
    public static class WorldSave
    {
        public const string Game = "FantasySim";

        /// <summary>The version of the simulation, as written in every save.</summary>
        public static string Version { get; } = typeof(WorldSave).Assembly.GetName().Version!.ToString(3);

        /// <summary>When a type or field that is part of a world gets a new name, add it here with Renamed(before, now).</summary>
        private static readonly Lazy<GraphSettings> Settings = new Lazy<GraphSettings>(() => new GraphSettings(new[]
        {
            typeof(Simulation), typeof(SimClock), typeof(Rng), typeof(AbilityScores), typeof(DiceRoll), typeof(StandardNeeds), typeof(UtilityBrain<>), typeof(Genome), typeof(SpellDefinition), typeof(FolkCulture),
            typeof(GameWorld), typeof(GridPathfinder), typeof(EventBus), typeof(NameBook), typeof(NeedSet), typeof(DiplomaticLedger), typeof(Tale), typeof(Market), typeof(FamilyTree)
        }.Select(t => t.Assembly).ToArray())
            // These moved to Groundwork in 0.7.1.
            .Renamed("FantasySim.Core.Rng", "Groundwork.Foundation.Rng")
            .Renamed("FantasySim.Core.GridPoint", "Groundwork.Foundation.GridPoint")
            .Renamed("FantasySim.Core.GridPoint.Directions8", "Groundwork.Foundation.GridPoint.Directions8")
            .Renamed("FantasySim.Core.OrderedMap`2", "Groundwork.Foundation.OrderedMap`2")
            .Renamed("FantasySim.Core.OrderedMap`2+Entry", "Groundwork.Foundation.OrderedMap`2+Entry")
            // Scores can grow since 0.21.0.
            .Renamed("FantasySim.Simulation.Creatures.Creature.Abilities", "FantasySim.Simulation.Creatures.Creature.OwnAbilities")
            // These followed in 0.7.2.
            .Renamed("FantasySim.AI.UtilityBrain`1", "Groundwork.UtilityAI.UtilityBrain`1")
            .Renamed("FantasySim.AI.UtilityAction`1", "Groundwork.UtilityAI.UtilityAction`1")
            .Renamed("FantasySim.AI.IUtilityAction`1", "Groundwork.UtilityAI.IUtilityAction`1")
            .Renamed("FantasySim.AI.ActionScore", "Groundwork.UtilityAI.ActionScore")
            .Renamed("FantasySim.Genetics.Gene", "Groundwork.Genetics.Gene")
            .Renamed("FantasySim.Genetics.Inheritance", "Groundwork.Genetics.Inheritance")
            .Renamed("FantasySim.Genetics.Genome", "Groundwork.Genetics.Genome")
            .Renamed("FantasySim.Genetics.GeneTemplate", "Groundwork.Genetics.GeneTemplate")
            .Renamed("FantasySim.Genetics.MutationSettings", "Groundwork.Genetics.MutationSettings")
            .Renamed("FantasySim.Genetics.MutationSettings.Default", "Groundwork.Genetics.MutationSettings.Default")
            .Renamed("FantasySim.Genetics.MutationSettings.None", "Groundwork.Genetics.MutationSettings.None")
            .Renamed("FantasySim.Evolution.GenePool", "Groundwork.Genetics.GenePool")
            .Renamed("FantasySim.Needs.Need", "Groundwork.Needs.Need")
            .Renamed("FantasySim.Needs.NeedSet", "Groundwork.Needs.NeedSet")
            .Renamed("FantasySim.Needs.NeedDefinition", "Groundwork.Needs.NeedDefinition")
            .Renamed("FantasySim.Stats.Dice", "Groundwork.Dice.DiceRoll")
            .Renamed("FantasySim.Core.EventBus", "Groundwork.Events.EventBus")
            .Renamed("FantasySim.World.Navigation.Pathfinder", "Groundwork.Pathfinding.GridPathfinder"));

        /// <summary>The usual save folder on this computer.</summary>
        public static SaveStore DefaultStore() => SaveStore.ForGame(Game);

        /// <summary>What a list of saves shows about this world.</summary>
        public static SaveInfo Describe(Simulation sim, string title = "")
        {
            var info = new SaveInfo { Game = Game, GameVersion = Version, Title = title };
            info.Details["Seed"] = sim.Config.Seed.ToString();
            info.Details["Year"] = sim.Clock.Year.ToString();
            info.Details["Season"] = sim.Clock.Season.ToString();
            info.Details["People"] = sim.Creatures.All.Count(c => c.IsAlive && c.Species.IsSapient).ToString();
            info.Details["Villages"] = sim.Settlements.All.Count().ToString();
            return info;
        }

        public static void Write(Simulation sim, Stream to, string title = "") => SaveFile.Write(to, Describe(sim, title), s => WriteWorld(sim, s));

        public static Simulation Read(Stream from)
        {
            Simulation? sim = null;
            SaveFile.Read(from, (info, s) => sim = ReadWorld(info, s), Game);
            return sim!;
        }

        public static SaveSlot Save(this SaveStore store, string name, Simulation sim) => store.Save(name, Describe(sim, name), s => WriteWorld(sim, s));

        /// <summary>Loads a world. If the save is damaged, the one before it is used.</summary>
        public static Simulation Load(this SaveStore store, string name, out bool fromBackup)
        {
            Simulation? sim = null;
            store.Load(name, (info, s) => sim = ReadWorld(info, s), out fromBackup);
            return sim!;
        }

        private static void WriteWorld(Simulation sim, Stream to)
        {
            // Commands are code and cannot be saved, so any still waiting are carried out first.
            sim.RunCommands();
            GraphWriter.Write(to, sim.Config, Settings.Value);
            GraphWriter.Write(to, sim, Settings.Value);
        }

        private static Simulation ReadWorld(SaveInfo info, Stream from)
        {
            if (System.Version.TryParse(info.GameVersion, out var made) && made > new Version(Version))
                throw new SaveException($"This world was saved by version {info.GameVersion}, which is newer than this one ({Version}).");
            var config = GraphReader.Read<SimulationConfig>(from, Settings.Value);
            // Nobody left out a system on purpose that did not exist yet.
            if (made != null && made < new Version(0, 21, 0)) config.Systems |= WorldSystems.Ambitions;
            if (made != null && made < new Version(0, 26, 0)) config.Systems |= WorldSystems.Rumours;
            if (made != null && made < new Version(0, 28, 0)) config.Systems |= WorldSystems.Dragons;
            // The systems are built and connected as usual, and then given back what they knew.
            var sim = new Simulation(config);
            GraphReader.Fill(from, sim, Settings.Value);
            GrowUpLater(sim);
            sim.Chronicle.Recall();
            sim.Factory.KeepNames(sim.Creatures.All.Concat(sim.Dead));
            return sim;
        }

        /// <summary>
        /// Before 0.10.1 some peoples were grown at eight. In a world from then, whoever was already grown becomes as much older
        /// as growing up now takes longer, with as many years left to live as before. Children just have further to go.
        /// </summary>
        private static void GrowUpLater(Simulation sim)
        {
            var hurried = sim.Species.All.Where(s => s.IsSapient && s.MaturityYears < SpeciesDefinition.AdultAge).ToList();
            foreach (var species in hurried)
            {
                long extra = sim.Clock.YearsToTicks(SpeciesDefinition.AdultAge - species.MaturityYears);
                foreach (var c in sim.Creatures.All.Where(c => c.Species == species && c.IsAdult(sim.Clock)))
                {
                    c.BirthTick -= extra;
                    c.LifespanTicks += extra;
                }
                species.MaturityYears = SpeciesDefinition.AdultAge;
            }
        }
    }
}
