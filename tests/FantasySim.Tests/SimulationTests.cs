using FantasySim.Core;
using FantasySim.Simulation;
using FantasySim.Simulation.Events;
using Xunit;
using Sim = FantasySim.Simulation.Simulation;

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
}
