using System.Text.RegularExpressions;
using FantasySim.Simulation;
using FantasySim.Simulation.Creatures;
using FantasySim.Simulation.Events;
using FantasySim.Simulation.Saving;
using FantasySim.Simulation.Species;
using Groundwork.Foundation;
using Xunit;
using Sim = FantasySim.Simulation.Simulation;

namespace FantasySim.Tests;

/// <summary>The chronicle tells one event in one line, whatever came of it, and no two monsters share a name.</summary>
public class ChronicleTests
{
    private readonly Sim _sim = Sim.Create(SimulationConfig.Default(42));

    private Creature Hero(Func<Creature, bool>? fits = null)
        => _sim.Creatures.All.First(c => c.Species.IsSapient && c.IsAdult(_sim.Clock) && c.Epithet == null && c.Calling != Calling.Bard && (fits == null || fits(c)));

    private Creature Beast(string species, Creature? near = null) => _sim.Factory.CreateFounder(_sim.Species.TryGet(species)!, near?.Position ?? default, 5f);

    private List<string> LinesOf(Action what)
    {
        int before = _sim.Chronicle.Count;
        what();
        return _sim.Chronicle.Entries.Skip(before).Select(e => e.Text).ToList();
    }

    [Fact]
    public void SlayingATroll_IsOneLine_WithTheNamesItEarned()
    {
        var hero = Hero();
        var troll = Beast("troll", hero);
        var lines = LinesOf(() => _sim.Combat.DealDamage(hero, troll, 9999f, "slain by " + hero.Label));

        var line = Assert.Single(lines, l => l.Contains(troll.Name));
        Assert.StartsWith($"{hero.Name} {hero.FamilyName} slew the troll {troll.Name}", line);
        Assert.EndsWith("is now known as the Trollbane.", line);
        Assert.NotNull(hero.Treasure);
        Assert.Contains($", named their {hero.Treasure!.Kind.ToString().ToLowerInvariant()} {hero.Treasure.Name}, and ", line);

        // The troll and the hero each have it in their own story, and so does the saved world.
        var entry = _sim.Chronicle.Entries.Single(e => e.Text == line);
        Assert.True(entry.Involves(hero.Id) && entry.Involves(troll.Id));
        Assert.Contains(_sim.Lives.Of(hero.Id)!.Events, e => e.Text.StartsWith($"{hero.Name} slew the troll"));
    }

    [Fact]
    public void ASecondTroll_IsJustADeath()
    {
        var hero = Hero();
        foreach (var troll in new[] { Beast("troll", hero), Beast("troll", hero) })
            _sim.Combat.DealDamage(hero, troll, 9999f, "slain by " + hero.Label);
        var lines = _sim.Chronicle.Entries.Select(e => e.Text).Where(t => t.Contains("troll")).ToList();
        Assert.Equal(2, lines.Count);
        Assert.Contains($"was slain by {hero.FullName}.", lines[1]);
    }

    [Fact]
    public void AWedding_IsOneLine()
    {
        var lines = LinesOf(() =>
        {
            var a = Hero(c => c.PartnerId.IsNone); var b = Hero(c => c != a && c.PartnerId.IsNone);
            _sim.Events.Publish(new PartnershipEvent(_sim.Clock.Tick, a, b));
            _sim.Events.Publish(new FamilyMomentEvent(_sim.Clock.Tick, "test", a, $"{a.Label} married {b.Label} in the rain", 2, a.Position));
        });
        Assert.EndsWith(" in the rain.", Assert.Single(lines, l => l.Contains("partners") || l.Contains("in the rain")));
    }

    [Fact]
    public void AMurderForAnArtifact_IsOneLine()
    {
        var mad = Hero(); var victim = Hero(c => c != mad);
        _sim.Combat.DealDamage(mad, Beast("troll", mad), 9999f, "slain by " + mad.Label);
        var artifact = mad.Treasure!;
        var lines = LinesOf(() =>
        {
            _sim.Kill(victim, "slain by " + mad.Label, mad);
            _sim.Events.Publish(new MadnessEvent(_sim.Clock.Tick, mad, artifact, $"{mad.Label} killed {victim.Label}, who had only admired {artifact.Name}", 3, victim, $"had only admired {artifact.Name}"));
        });
        Assert.EndsWith($". {victim.Name} had only admired {artifact.Name}.", Assert.Single(lines, l => l.StartsWith(victim.Label) && l.Contains("was slain by")));
        Assert.DoesNotContain(lines, l => l.Contains("who had only"));
    }

    [Fact]
    public void AHungryThief_IsNewsOnceAWeek()
    {
        var thief = Hero();
        var lines = LinesOf(() => { for (int i = 0; i < 5; i++) _sim.Events.Publish(new LarderTheftEvent(_sim.Clock.Tick, thief, $"Somebody caught {thief.Label} stealing from a larder.")); });
        Assert.Single(lines);
    }

    [Fact]
    public void AFeatAfterManyOthers_ReadsWell()
    {
        var hero = Hero();
        for (int i = 0; i < 12 && hero.Epithet == null; i++) _sim.Combat.DealDamage(hero, Beast("wolf", hero), 9999f, "slain by " + hero.Label);
        Assert.NotNull(hero.Epithet);
        Assert.DoesNotContain(_sim.Chronicle.Entries, e => e.Text.Contains(",,") || e.Text.Contains(", and named") && e.Text.Contains(", is now"));
    }

    [Fact]
    public void NoTwoLivingPeople_HaveTheSameFullName_AfterABirth()
    {
        _sim.RunYears(3);
        var born = _sim.Creatures.All.Where(c => c.Species.IsSapient && c.BirthTick > 0 && c.Namesake == null).ToList();
        Assert.NotEmpty(born);
        Assert.All(born, b => Assert.DoesNotContain(_sim.Creatures.All, o => o != b && o.IsAlive && o.BirthTick < b.BirthTick && o.FullName == b.FullName));
    }

    [Fact]
    public void NoTwoFounders_HaveTheSameFullName()
    {
        for (int seed = 1; seed <= 20; seed++)
        {
            var people = Sim.Create(SimulationConfig.Default(seed)).Creatures.All.Where(c => c.Species.IsSapient).Select(c => c.FullName).ToList();
            Assert.Equal(people.Count, people.Distinct().Count());
        }
    }

    [Theory]
    [InlineData("wolf")]
    [InlineData("bear")]
    [InlineData("troll")]
    [InlineData("dragon")]
    [InlineData("unicorn")]
    public void NoTwoMonsters_HaveTheSameName(string species)
    {
        var names = Enumerable.Range(0, 150).Select(_ => Beast(species).Name).ToList();
        Assert.Equal(names.Count, names.Distinct().Count());
        Assert.All(names.Take(100), n => Assert.Matches("^[A-Z][a-z]+$", n));
    }

    [Fact]
    public void MonstersNamedBeforeASave_KeepTheirNamesToThemselves()
    {
        var folder = Path.Combine(Path.GetTempPath(), "fantasysim-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new Groundwork.Saves.SaveStore(folder, WorldSave.Game);
            store.Save("names", _sim);
            var loaded = store.Load("names", out _);
            var old = _sim.Creatures.All.Where(c => c.Species.Id == "wolf").Select(c => c.Name).ToHashSet();
            Assert.NotEmpty(old);
            for (int i = 0; i < 200; i++) Assert.DoesNotContain(loaded.Factory.CreateFounder(loaded.Species.TryGet("wolf")!, default, 1f).Name, old);
        }
        finally { Directory.Delete(folder, true); }
    }

    /// <summary>A few years of history, checked for everything that makes a line hard to read.</summary>
    [Fact]
    public void AWorldsHistory_ReadsWell()
    {
        _sim.RunYears(3);
        foreach (var e in _sim.Chronicle.Entries)
        {
            Assert.DoesNotMatch(@"[\[\]{}]|  |\.\.|,,|\s[.,]", e.Text); // no leftovers of how it was written
            Assert.Matches("^[A-Z].*[.!?\"]$", e.Text);
        }
        var slain = _sim.Chronicle.Entries.Select(e => Regex.Match(e.Text, @"^(\w+) the (wolf|bear|troll|dragon|unicorn)\b.* was slain")).Where(m => m.Success).Select(m => m.Groups[1].Value).ToList();
        Assert.Equal(slain.Count, slain.Distinct().Count());
        Assert.DoesNotContain(_sim.Chronicle.Entries.GroupBy(e => (e.Tick, e.Text)), g => g.Count() > 1);
    }
}
