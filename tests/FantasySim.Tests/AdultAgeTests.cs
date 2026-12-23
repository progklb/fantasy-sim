using FantasySim.Simulation;
using FantasySim.Simulation.Creatures;
using FantasySim.Simulation.Events;
using FantasySim.Simulation.Saving;
using FantasySim.Simulation.Species;
using Xunit;
using Sim = FantasySim.Simulation.Simulation;

namespace FantasySim.Tests;

/// <summary>No people counts as grown before 18, whatever the species, and however the world came to be.</summary>
public class AdultAgeTests
{
    private static void AssertCouplesAreGrown(Sim sim)
    {
        foreach (var c in sim.Creatures.All.Where(c => c.Species.IsSapient && (!c.PartnerId.IsNone || c.Pregnancy != null || c.Calling != Calling.None)))
            Assert.True(c.AgeYears(sim.Clock) >= 17.99f, $"{c.FullName} the {c.Species.Name} is only {c.AgeYears(sim.Clock):0.0}.");
    }

    [Theory]
    [InlineData(1)]
    [InlineData(7)]
    [InlineData(42)]
    public void Founders_WereGrown_WhenTheirChildrenWereBorn(int seed)
    {
        var sim = Sim.Create(SimulationConfig.Default(seed));
        int children = 0;
        foreach (var parent in sim.Creatures.All.Where(c => c.Species.IsSapient))
            foreach (var child in parent.Children.Select(id => sim.Creatures.Get(id)!))
            {
                children++;
                Assert.True(child.BirthTick - parent.BirthTick >= (long)(parent.Species.MaturityYears * sim.Clock.TicksPerYear), $"{parent.FullName} was too young to have {child.Name}.");
                Assert.True(parent.LifespanTicks > sim.Clock.Tick - parent.BirthTick);
            }
        Assert.True(children > 0);
    }

    [Theory]
    [InlineData(3)]
    [InlineData(8)]
    public void NobodyMarriesOrHasChildren_Before18(int seed)
    {
        var sim = Sim.Create(SimulationConfig.Default(seed));
        var tooYoung = new List<string>();
        int weddings = 0;
        void Check(Creature c, string what)
        {
            if (c.Species.IsSapient && c.AgeYears(sim.Clock) < 17.99f) tooYoung.Add($"{c.FullName} {what} at {c.AgeYears(sim.Clock):0.0}");
        }
        sim.Events.Subscribe<PartnershipEvent>(e => { weddings++; Check(e.A, "married"); Check(e.B, "married"); });
        sim.Events.Subscribe<ConceptionEvent>(e => { Check(e.Mother, "conceived"); Check(e.Father, "conceived"); });

        AssertCouplesAreGrown(sim);
        sim.RunDays(3 * 28);
        AssertCouplesAreGrown(sim);
        Assert.Empty(tooYoung);
        Assert.True(weddings > 0, "Nobody married, so nothing was tested.");
    }

    [Fact]
    public void EveryPeople_GrowsUpAt18OrLater_EvenOneAddedByAGame()
    {
        var catalog = SpeciesCatalog.CreateDefault();
        catalog.Add(new SpeciesDefinition { Id = "sprite", Name = "Sprite", Plural = "Sprites", IsSapient = true, MaturityYears = 5f });
        Assert.All(catalog.All.Where(s => s.IsSapient), s => Assert.True(s.MaturityYears >= SpeciesDefinition.AdultAge, s.Name));
        Assert.True(catalog["rabbit"].MaturityYears < 1f, "Beasts should grow up as fast as ever.");
    }

    /// <summary>In 0.7.0 goblins were grown at eight. The grown people of that world have to stay grown, not become married children.</summary>
    [Fact]
    public void AnOlderWorld_KeepsItsAdults()
    {
        using var file = File.OpenRead(Path.Combine(AppContext.BaseDirectory, "Saves", "0.7.0.save"));
        var sim = WorldSave.Read(file);
        Assert.All(sim.Species.All.Where(s => s.IsSapient), s => Assert.True(s.MaturityYears >= SpeciesDefinition.AdultAge, s.Name));
        Assert.Contains(sim.Creatures.All, c => c.Species.Id is "goblin" or "orc" && !c.PartnerId.IsNone);
        AssertCouplesAreGrown(sim);
        // Growing older on paper must not bring anyone closer to dying of old age.
        Assert.DoesNotContain(sim.Creatures.All, c => c.Species.IsSapient && sim.Clock.Tick - c.BirthTick > c.LifespanTicks);
    }
}
