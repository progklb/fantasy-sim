using System.Text.RegularExpressions;
using FantasySim.Simulation;
using FantasySim.Simulation.Events;
using FantasySim.Simulation.Saving;
using Xunit;
using Sim = FantasySim.Simulation.Simulation;

namespace FantasySim.Tests;

/// <summary>The core announces what happens and asks <see cref="IStoryInfluence"/>. It knows nothing else about the stories.</summary>
public class StoryBoundaryTests
{
    private static readonly string[] Core = { "Arcana", "Behaviours", "Combat", "Creatures", "Engine", "Lineages", "Social", "Species", "Trade" };

    [Fact]
    public void TheCore_DoesNotKnowTheStories()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder != null && !File.Exists(Path.Combine(folder.FullName, "FantasySim.sln"))) folder = folder.Parent;
        Assert.NotNull(folder);
        string source = Path.Combine(folder!.FullName, "src", "FantasySim.Simulation");
        var story = new Regex(@"\b[sS]im\.(Families|Wars|Villages|Tales|Deeds|Saga|Chronicle|Lives|Fights)\b|using FantasySim\.Simulation\.(Lore|History)\b");
        var files = Core.SelectMany(f => Directory.GetFiles(Path.Combine(source, f), "*.cs", SearchOption.AllDirectories)).ToList();
        Assert.True(files.Count > 30);
        Assert.Empty(files.SelectMany(f => File.ReadLines(f).Where(l => story.IsMatch(l)).Select(l => $"{Path.GetFileName(f)}: {l.Trim()}")));
    }

    [Theory]
    [InlineData(StorySystems.None)]
    [InlineData(StorySystems.All & ~StorySystems.Families)]
    [InlineData(StorySystems.All & ~StorySystems.Wars)]
    [InlineData(StorySystems.All & ~StorySystems.Villages)]
    public void TheWorld_GoesOn_WithoutAStorySystem(StorySystems stories)
    {
        var sim = Sim.Create(new SimulationConfig { Seed = 42, Stories = stories });
        int families = 0, wars = 0, villages = 0;
        sim.Events.Subscribe<FamilyMomentEvent>(_ => families++);
        sim.Events.Subscribe<WarMomentEvent>(_ => wars++);
        sim.Events.Subscribe<VillageMomentEvent>(_ => villages++);
        sim.RunDays(70);

        Assert.True(sim.Creatures.All.Count(c => c.Species.IsSapient) > 40);
        Assert.Equal(stories.HasFlag(StorySystems.Families), families > 0);
        Assert.Equal(stories.HasFlag(StorySystems.Villages), villages > 0);
        if (!stories.HasFlag(StorySystems.Wars)) Assert.Equal(0, wars);

        var file = new MemoryStream();
        WorldSave.Write(sim, file);
        var loaded = WorldSave.Read(new MemoryStream(file.ToArray()));
        loaded.RunDays(1);
        Assert.Equal(stories, loaded.Config.Stories);
        Assert.Equal(stories.HasFlag(StorySystems.Families), loaded.Families.IsOn);
    }

    [Fact]
    public void AWar_IsReported_EvenWithoutItsStories()
    {
        var sim = Sim.Create(new SimulationConfig { Seed = 42, Stories = StorySystems.None });
        sim.RunDays(3);
        var (a, b) = (sim.Settlements.All.First(), sim.Settlements.All.Last());
        var war = sim.Diplomacy.Ledger.DeclareWar(a.Id, b.Id, "a poisoned well", sim.Clock.Tick);
        sim.Events.Publish(new PeaceEvent(sim.Clock.Tick, war, a, b, a, true));
        Assert.Equal($"{a.Name} and {b.Name} made peace, and {a.Name} had won. {b.Name} will pay for it every season. Nobody died.", sim.Chronicle.Entries.Last().Text);
    }
}
