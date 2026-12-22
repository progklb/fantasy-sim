using FantasySim.Beliefs;
using FantasySim.Simulation;
using FantasySim.Simulation.Creatures;
using FantasySim.Simulation.Events;
using Xunit;
using Sim = FantasySim.Simulation.Simulation;

namespace FantasySim.Tests;

public class BeliefTests
{
    private static readonly Custom Feast = Custom.Rite(Rites.HarvestFeast);
    private static readonly Custom NoBoar = Custom.Taboo("boar");

    private static CustomSet Holding(params (Custom Custom, float Strength)[] customs)
    {
        var set = new CustomSet();
        foreach (var (c, s) in customs) set.Set(c, s);
        return set;
    }

    private static List<(CustomSet, float)> Village(params CustomSet[] people) => people.Select(p => (p, 1f)).ToList();

    [Fact]
    public void Customs_BlendTowardsNeighbours_AndFadeWhenNobodyKeepsThem()
    {
        var mine = Holding((NoBoar, 0.8f));
        var theirs = Holding((Feast, 1f));
        for (int i = 0; i < 30; i++) mine.BlendTowards(theirs, 0.2f);
        Assert.True(mine.Observes(Feast));
        Assert.Equal(0f, mine.Strength(NoBoar));
        Assert.Equal(1f, CustomSet.Similarity(theirs, Holding((Feast, 1f))));
        Assert.Equal(0f, CustomSet.Similarity(theirs, Holding((NoBoar, 1f))));
    }

    [Fact]
    public void Culture_AdoptsWhatMostPeopleKeep_AndRemembersWhy()
    {
        var culture = new FolkCulture();
        culture.Explain(NoBoar, "since the plague");
        var change = culture.Update(Village(Holding((NoBoar, 0.9f)), Holding((NoBoar, 0.6f)), Holding((Feast, 0.5f))), 10);
        var tradition = Assert.Single(change.Adopted);
        Assert.Equal(NoBoar, tradition.Custom);
        Assert.Equal("since the plague", tradition.Origin);

        change = culture.Update(Village(new CustomSet(), new CustomSet()), 20);
        Assert.Equal(NoBoar, Assert.Single(change.Lapsed).Custom);
        Assert.False(culture.Keeps(NoBoar));
    }

    [Fact]
    public void Culture_HonoursOnlyOneCalling_AndReplacesItWhenOutshone()
    {
        var warrior = Custom.Honour("Warrior"); var wizard = Custom.Honour("Wizard");
        var culture = new FolkCulture();
        culture.Update(Village(Holding((warrior, 0.7f), (wizard, 0.6f))), 0);
        Assert.True(culture.Keeps(warrior));
        Assert.False(culture.Keeps(wizard));

        culture.Update(Village(Holding((warrior, 0.7f), (wizard, 0.75f))), 1);
        Assert.False(culture.Keeps(wizard)); // not a clear enough lead

        var change = culture.Update(Village(Holding((warrior, 0.6f), (wizard, 0.95f))), 2);
        Assert.True(culture.Keeps(wizard));
        Assert.False(culture.Keeps(warrior));
        Assert.Empty(change.Lapsed);
    }

    [Fact]
    public void Belief_MiraclesConvince_CrueltyEmbitters_HabitHasACeiling()
    {
        var b = new Belief(0.2f, 0.1f);
        b.Experience(0.4f, 0.3f);
        Assert.True(b.Faith > 0.5f && b.Worship > 0f);
        for (int i = 0; i < 10; i++) b.Experience(0.2f, -0.3f);
        Assert.True(b.Defiance > 0.5f);
        Assert.Equal(0f, b.Worship);

        var habit = new Belief(0.1f, 0f);
        for (int i = 0; i < 500; i++) habit.Practise(0.01f, 0f);
        Assert.True(habit.Faith <= 0.56f);
    }

    [Fact]
    public void Villages_HaveTraditions_ThatChildrenInherit()
    {
        var sim = Sim.Create(SmallWorld(3));
        int checkedChildren = 0;
        sim.Events.Subscribe<CreatureBornEvent>(e =>
        {
            if (!e.Child.Species.IsSapient || e.Father == null) return;
            foreach (var kv in e.Child.Customs.All)
            {
                Assert.True(e.Mother.Customs.Strength(kv.Key) > 0f || e.Father.Customs.Strength(kv.Key) > 0f);
                checkedChildren++;
            }
        });
        sim.RunYears(1);
        Assert.True(checkedChildren > 0);
        Assert.Contains(sim.TakeSnapshot().Settlements, s => s.Traditions.Count > 0);
    }

    [Fact]
    public void Smiting_ConvincesTheBereaved_AndTurnsThemAgainstTheGods()
    {
        var sim = Sim.Create(SmallWorld(4));
        var victim = sim.Creatures.All.First(c => c.Species.IsSapient && Partner(sim, c) != null);
        var partner = Partner(sim, victim)!;
        partner.Belief.Set(0.3f, 0.1f);
        sim.Divine.Smite(victim.Id);
        sim.Step();
        Assert.False(victim.IsAlive);
        Assert.True(partner.Belief.Devotion < 0f);
        Assert.True(partner.Belief.Faith > 0.4f);
    }

    [Fact]
    public void AnsweredPrayers_WinWorship()
    {
        var sim = Sim.Create(SmallWorld(3));
        var outcomes = new List<PrayerOutcome>();
        sim.Events.Subscribe<PrayerEvent>(e => outcomes.Add(e.Outcome));
        sim.RunDays(10);
        var village = sim.Settlements.All.OrderByDescending(s => s.Population).First();
        Creature[] People() => sim.Creatures.All.Where(c => c.SettlementId == village.Id).ToArray();

        foreach (var c in People()) sim.Divine.Plague(c.Id);
        sim.Step();
        // People who see the gods send a plague turn against them and will not pray, so restore their faith once it has landed.
        foreach (var c in People()) c.Belief.Set(0.4f, 0.1f);
        for (int day = 0; day < 6 && !sim.Religion.Prayers.Any(p => p.CommunityId == village.Id && p.Kind == PrayerKind.Healing); day++) sim.RunDays(1);
        var prayer = Assert.Single(sim.Religion.Prayers, p => p.CommunityId == village.Id && p.Kind == PrayerKind.Healing);

        float before = People().Average(c => c.Belief.Worship);
        sim.Divine.Bless(People()[0].Id);
        sim.Step();
        Assert.Contains(PrayerOutcome.AnsweredByGods, outcomes);
        // That prayer is over. Others who are still sick may already have begun another.
        Assert.DoesNotContain(prayer, sim.Religion.Prayers);
        Assert.True(People().Average(c => c.Belief.Worship) > before);
    }

    [Theory]
    [InlineData(0.8f, Stance.Worship)]
    [InlineData(-0.8f, Stance.Defiance)]
    public void StrongFeelings_ProduceProphetsAndCults(float devotion, Stance expected)
    {
        var sim = Sim.Create(SmallWorld(3));
        sim.RunDays(3);
        foreach (var c in sim.Creatures.All.Where(c => c.Species.IsSapient)) c.Belief.Set(0.9f, devotion);
        sim.RunDays(50);
        var cult = sim.Religion.Cults.FirstOrDefault(c => c.Stance == expected);
        Assert.NotNull(cult);
        Assert.Contains(sim.TakeSnapshot().Cults, c => c.Id == cult!.Id && c.Members > 0);
        Assert.DoesNotContain(sim.Religion.Cults, c => c.Stance != expected);
    }

    private static Creature? Partner(Sim sim, Creature c)
    {
        var p = sim.Creatures.Get(c.PartnerId);
        return p != null && p.IsAlive && p.Position.StepsTo(c.Position) <= 8 ? p : null;
    }

    private static SimulationConfig SmallWorld(int seed)
    {
        var cfg = SimulationConfig.Default(seed);
        cfg.World.Width = 64;
        cfg.World.Height = 32;
        return cfg;
    }
}
