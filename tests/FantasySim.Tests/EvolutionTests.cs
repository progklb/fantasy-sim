using System.Linq;
using FantasySim.Evolution;
using FantasySim.Simulation;
using FantasySim.Simulation.Creatures;
using FantasySim.Simulation.Events;
using FantasySim.Simulation.Lineages;
using FantasySim.Simulation.Species;
using Groundwork.Foundation;
using Groundwork.Genetics;
using Sim = FantasySim.Simulation.Simulation;
using Xunit;

namespace FantasySim.Tests;

public class EvolutionTests
{
    private static readonly Adaptation Cold = new("cold", ("fur", 0.4f), ("size", -0.2f));
    private static readonly GenePool Ancestors = new(new Dictionary<string, float> { ["fur"] = 0.4f, ["size"] = 0.5f });

    private static Genome Animal(float fur, float size)
    {
        var g = new Genome();
        g.Set(new Gene("fur", fur, fur));
        g.Set(new Gene("size", size, size));
        return g;
    }

    [Fact]
    public void Shaping_PullsGenesTowardsTheAdaptedForm_ButNotBeyondIt()
    {
        var g = Animal(0.4f, 0.5f);
        Cold.Shape(g, Ancestors, 0.5f);
        Assert.Equal(0.6f, g.Get("fur"), 0.01f);
        Assert.Equal(0.4f, g.Get("size"), 0.01f);

        for (int i = 0; i < 50; i++) Cold.Shape(g, Ancestors, 0.5f);
        Assert.Equal(0.8f, g.Get("fur"), 0.01f);

        var giant = Animal(0.95f, 0.1f);
        Cold.Shape(giant, Ancestors, 1f);
        Assert.Equal(0.95f, giant.Get("fur"), 0.01f);
        Assert.Equal(0.1f, giant.Get("size"), 0.01f);
    }

    [Fact]
    public void Newcomers_WaterDownWhatIsolationBuildsUp()
    {
        float Drift(int newcomersPerGeneration)
        {
            var rng = new Rng(5);
            var templates = new[] { new GeneTemplate("fur", 0.4f, 0.1f), new GeneTemplate("size", 0.5f, 0.1f) };
            var people = Enumerable.Range(0, 30).Select(_ => Genome.Random(rng, templates)).ToList();
            for (int generation = 0; generation < 5; generation++)
            {
                for (int i = 0; i < newcomersPerGeneration; i++) people[i] = Genome.Random(rng, templates);
                var children = Enumerable.Range(0, 30).Select(_ => Genome.Cross(rng.Pick(people), rng.Pick(people), rng)).ToList();
                foreach (var c in children) Cold.Shape(c, Ancestors, 0.2f);
                people = children;
            }
            return Cold.Progress(GenePool.Of(people), Ancestors, Ancestors);
        }

        float isolated = Drift(0), mixed = Drift(15);
        Assert.InRange(isolated, 0.4f, 1f);
        Assert.True(mixed < isolated - 0.1f, $"isolated {isolated}, mixed {mixed}");
    }

    [Fact]
    public void FamilyTree_KnowsAncestorsAndExtinctions()
    {
        var tree = new FamilyTree();
        var goblin = tree.Plant("goblin", Ancestors, 20);
        tree.Plant("elf", Ancestors, 10);
        var frost = tree.Branch("frost", goblin, 100, Cold, Ancestors, 8);
        var blood = tree.Branch("blood", frost, 200, Cold, Ancestors, 8);
        var cave = tree.Branch("cave", goblin, 150, Cold, Ancestors, 8);

        Assert.Same(goblin, tree.CommonAncestor("blood", "cave"));
        Assert.Same(frost, tree.CommonAncestor("blood", "frost"));
        Assert.Null(tree.CommonAncestor("blood", "elf"));
        Assert.Equal(2, blood.Depth);
        Assert.Equal(4, goblin.WithDescendants().Count());

        var gone = tree.Count(new Dictionary<string, int> { ["goblin"] = 25, ["elf"] = 9, ["blood"] = 12, ["cave"] = 3 }, 300);
        Assert.Same(frost, Assert.Single(gone));
        Assert.True(frost.IsExtinct);
        Assert.Equal(25, goblin.Peak);
        Assert.Empty(tree.Count(new Dictionary<string, int> { ["goblin"] = 25, ["elf"] = 9, ["blood"] = 12, ["cave"] = 3 }, 400));
    }

    [Fact]
    public void NewKinds_StayPartOfTheirLine()
    {
        var original = SpeciesCatalog.CreateDefault();
        var world = original.Copy();
        var elf = world["elf"];
        var frost = world.Add(elf.Branch("frost-elf", "Frost Elf", "Frost Elves"));
        frost.Aptitudes["furs"] = 1.9f;
        var rng = new Rng(1);

        Assert.Null(original.TryGet("frost-elf"));
        Assert.NotEqual(1.9f, elf.AptitudeFor("furs"));
        Assert.True(frost.Is("elf"));
        Assert.False(elf.Is("frost-elf"));
        Assert.True(world.CanInterbreed(frost, elf));
        Assert.Equal("halfelf", world.OffspringSpecies(frost, world["human"], rng)!.Id);
        Assert.Same(frost, world.OffspringSpecies(world["halfelf"], frost, rng));
        Assert.Null(world.OffspringSpecies(frost, world["dwarf"], rng));

        // Cousins trust each other less than their own, but old hatreds are inherited.
        Assert.InRange(world.Relation(frost, elf), 0.1f, 0.49f);
        Assert.Equal(world.Relation(elf, world["orc"]), world.Relation(frost, world["orc"]));
        Assert.Equal(0, frost.InitialPopulation);
    }

    [Fact]
    public void IsolatedVillages_BecomePeoplesOfTheirOwn()
    {
        var cfg = SimulationConfig.Default(2);
        cfg.Tuning.Evolution.Speed = 2f;
        var sim = Sim.Create(cfg);
        KindAroseEvent? arose = null;
        sim.Events.Subscribe<KindAroseEvent>(e => { if (e.Homeland != null) arose ??= e; });
        for (int season = 0; season < 48 && arose == null; season++) sim.RunDays(sim.Clock.DaysPerSeason);
        Assert.NotNull(arose);

        var kind = arose!.Kind;
        Assert.True(sim.Clock.Year >= 7);
        Assert.NotNull(kind.Parent);
        Assert.NotEqual(CreatureFactory.TypicalAbilities(kind.Parent!).ToArray(), CreatureFactory.TypicalAbilities(kind).ToArray());

        var members = sim.Creatures.All.Where(c => c.Species == kind).ToList();
        Assert.True(members.Count >= 10);
        Assert.All(members, c => Assert.Equal(arose.Homeland!.Id, c.BirthVillageId));
        Assert.True(sim.Evolution.Tree.Find(kind.Id)!.DescendsFrom(sim.Evolution.Tree.Find(kind.Root.Id)!));

        var seen = sim.TakeSnapshot().Kinds.Single(k => k.Id == kind.Id);
        Assert.Equal(members.Count, seen.Population);
        Assert.Equal(arose.Homeland!.Name, seen.Homeland);
        Assert.Contains(sim.Chronicle.Entries, e => e.Text.Contains("people call them the " + kind.Plural.ToLowerInvariant()));
        Assert.Contains(sim.Saga.Events, e => e.Text.Contains(kind.Plural.ToLowerInvariant()));
    }

    [Fact]
    public void WithoutEvolution_SpeciesStayAsTheyAre()
    {
        var cfg = SimulationConfig.Default(3);
        cfg.World.Width = 64;
        cfg.World.Height = 32;
        cfg.Tuning.Evolution.Speed = 0f;
        var sim = Sim.Create(cfg);
        sim.RunYears(6);
        Assert.Empty(sim.Evolution.NewKinds);
        Assert.DoesNotContain(sim.TakeSnapshot().Kinds, k => k.ParentId != null);
    }
}
