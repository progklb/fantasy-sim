using FantasySim.Core;
using FantasySim.Simulation;
using FantasySim.Simulation.Events;
using Groundwork.Dice;
using Sim = FantasySim.Simulation.Simulation;
using Xunit;

namespace FantasySim.Tests;

public class SimulationTests
{
    private static SimulationConfig SmallWorld(int seed)
    {
        var cfg = SimulationConfig.Default(seed);
        cfg.World.Width = 64;
        cfg.World.Height = 32;
        return cfg;
    }

    [Fact]
    public void WorldGeneration_HasLandWaterAndFood()
    {
        var sim = Sim.Create(SmallWorld(1));
        var tiles = sim.World.Map.AllTiles.ToList();
        Assert.Contains(tiles, t => t.IsWater);
        Assert.True(tiles.Count(t => !t.IsWater) > tiles.Count / 4);
        Assert.Contains(tiles, t => t.Plant != null && t.Plant.HasFood);
    }

    [Fact]
    public void SameSeed_ProducesIdenticalHistory()
    {
        string Run(int seed)
        {
            var sim = Sim.Create(SmallWorld(seed));
            sim.RunDays(10);
            var snap = sim.TakeSnapshot();
            return string.Join("|", snap.Creatures.OrderBy(c => c.Id).Select(c => $"{c.Id}:{c.X},{c.Y}:{c.HitPoints:0.00}"));
        }
        Assert.Equal(Run(9), Run(9));
        Assert.NotEqual(Run(9), Run(10));
    }

    [Fact]
    public void World_SurvivesAYear_WithPeopleAndVillages()
    {
        var sim = Sim.Create(SmallWorld(3));
        int births = 0;
        sim.Events.Subscribe<CreatureBornEvent>(_ => births++);
        sim.RunYears(1);
        var snap = sim.TakeSnapshot();
        Assert.Contains(snap.Creatures, c => c.IsSapient);
        Assert.NotEmpty(snap.Settlements);
        Assert.True(births > 0);
        Assert.True(sim.Chronicle.Count > 0);
    }

    [Fact]
    public void Snapshot_ExposesTilesOnlyWhenAsked()
    {
        var sim = Sim.Create(SmallWorld(2));
        Assert.Null(sim.TakeSnapshot().Tiles);
        var snap = sim.TakeSnapshot(includeTiles: true);
        Assert.Equal(snap.Width * snap.Height, snap.Tiles!.Count);
    }

    [Fact]
    public void Divine_SmiteKillsAndSpawnCreates()
    {
        var sim = Sim.Create(SmallWorld(4));
        var victim = sim.Creatures.All.First(c => c.Species.Id == "deer");
        sim.Divine.Smite(victim.Id);
        int unicornsBefore = sim.Census.Count("unicorn");
        sim.Divine.Spawn("unicorn", victim.Position, 3);
        sim.Step();
        Assert.False(victim.IsAlive);
        Assert.Equal(unicornsBefore + 3, sim.Census.Count("unicorn"));
    }

    [Fact]
    public void Creatures_HaveUniqueStatRolls()
    {
        var sim = Sim.Create(SmallWorld(5));
        var people = sim.Creatures.All.Where(c => c.Species.IsSapient).ToList();
        var distinct = people.Select(p => string.Join(",", Enumerable.Range(0, 6).Select(i => p.Abilities[(FantasySim.Stats.Ability)i]))).Distinct().Count();
        Assert.True(distinct > people.Count * 0.8);
    }

    [Fact]
    public void Foragers_CopeWhenRememberedFoodIsGone()
    {
        var sim = Sim.Create(SmallWorld(7));
        var map = sim.World.Map;
        foreach (var tile in map.AllTiles) tile.SetPlant(null);
        foreach (var c in sim.Creatures.All.Where(c => c.Species.CanEatPlants))
        {
            // Close enough to reach within a single step, but far enough that the memory is trusted unseen.
            var spot = map.TilesInRadius(c.Position, 3).FirstOrDefault(t => map.IsWalkable(t.Position) && t.Position.StepsTo(c.Position) == 2);
            if (spot == null) continue;
            c.Memory.Remember(FantasySim.Simulation.Creatures.MemoryKind.Food, spot.Position, sim.Tick);
            c.Needs[FantasySim.Needs.StandardNeeds.Hunger].Set(0.2f);
        }
        sim.RunDays(1);
        Assert.True(sim.Creatures.All.Any());
    }

    [Fact]
    public void CustomSpecies_CanBeAdded()
    {
        var catalog = FantasySim.Simulation.Species.SpeciesCatalog.CreateDefault();
        catalog.Add(new FantasySim.Simulation.Species.SpeciesDefinition
        {
            Id = "griffin", Name = "Griffin", Plural = "Griffins", Symbol = 'G',
            Diet = FantasySim.Simulation.Species.Diet.Carnivore, Size = FantasySim.Simulation.Species.CreatureSize.Large,
            Traits = FantasySim.Simulation.Species.Trait.Flying,
            AbilityBase = new FantasySim.Stats.AbilityScores(16, 15, 14, 3, 13, 8), Attack = new Groundwork.Dice.DiceRoll(2, 6),
            InitialPopulation = 3, PopulationCap = 8, PreferredTerrain = new[] { FantasySim.World.Map.Terrain.Mountain, FantasySim.World.Map.Terrain.Hills },
        });
        catalog.SetRelation("griffin", "human", -0.3f);
        var cfg = SmallWorld(6); cfg.Species = catalog;
        var sim = Sim.Create(cfg);
        Assert.Equal(3, sim.Census.Count("griffin"));
        sim.RunDays(3);
    }

    [Fact]
    public void PeopleRebuildingTheirHouse_StillBelongToTheirVillage()
    {
        var sim = Sim.Create(SimulationConfig.Default(42));
        int rebuilding = 0;
        for (int day = 0; day < 80; day++)
        {
            var villagers = sim.Creatures.All.Where(c => c.SettlementId != 0).ToList();
            sim.RunDays(1);
            foreach (var c in villagers)
            {
                if (!c.IsAlive || c.GangId != 0 || sim.World.Structures.Get(c.HomeId) is not { IsComplete: false }) continue;
                rebuilding++;
                Assert.NotEqual(0, c.SettlementId);
            }
        }
        Assert.True(rebuilding > 0, "No one had to rebuild, so this proves nothing.");
    }

    [Fact]
    public void AbandonedVillages_HaveNoPeopleLeft()
    {
        var sim = Sim.Create(SmallWorld(4));
        sim.RunDays(20);
        int abandoned = 0;
        sim.Events.Subscribe<FantasySim.Simulation.Events.SettlementAbandonedEvent>(_ => abandoned++);
        var village = sim.Settlements.All.OrderByDescending(s => s.Population).First();
        Assert.True(village.Population > 0);
        for (int hour = 0; hour < 24 * 30 && abandoned == 0; hour++)
        {
            // Everything they build falls down again, also what isn't finished yet: a village waits for its builders.
            foreach (var s in sim.World.Structures.All.Where(s => s.SettlementId == village.Id || !s.IsComplete).ToList()) sim.World.Structures.Remove(s);
            sim.Step();
            Assert.All(sim.Creatures.All.Where(c => c.SettlementId != 0), c => Assert.NotNull(sim.Settlements.Get(c.SettlementId)));
        }
        Assert.True(abandoned > 0, "No village was abandoned, so this proves nothing.");
    }
}
