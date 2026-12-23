using FantasySim.Legends;
using FantasySim.Simulation;
using FantasySim.Simulation.Creatures;
using FantasySim.Simulation.Events;
using FantasySim.Stats;
using Xunit;
using Sim = FantasySim.Simulation.Simulation;

namespace FantasySim.Tests;

/// <summary>Puts one magical thing into someone's hands and lets only the magic run, so each effect can be seen on its own.</summary>
public class EnchantmentTests
{
    private readonly Sim _sim = Sim.Create(SimulationConfig.Default(3));

    private Artifact Give(Enchantment magic, Creature to)
    {
        var a = _sim.Artifacts.Registry.Create("the Test Ring", ArtifactKind.Ring, "made for a test", 1, _sim.Clock.Tick, magic);
        _sim.Artifacts.Give(a, to, ArtifactChange.Given, "given for a test");
        return a;
    }

    private Creature Someone(Func<Creature, bool>? where = null)
        => _sim.Creatures.All.First(c => c.Species.IsSapient && c.IsAdult(_sim.Clock) && !c.IsElder(_sim.Clock) && c.Treasure == null && (where == null || where(c)));

    private void Days(int most, Func<bool> until)
    {
        for (int i = 0; i < most && !until(); i++) _sim.Enchantments.DailyUpdate();
        Assert.True(until(), $"nothing happened in {most} days");
    }

    private void Break(Artifact a) => _sim.Artifacts.Break(a, _sim.Artifacts.PositionOf(a), "broken for a test");

    [Fact]
    public void LongLife_LendsYears_AndTakesThemBack()
    {
        var c = Someone();
        long natural = c.LifespanTicks;
        var a = Give(Enchantment.LongLife, c);
        Days(100, () => c.LifespanTicks >= natural + 30 * _sim.Clock.TicksPerDay);
        Break(a);
        Assert.Equal(natural, c.LifespanTicks);
        Assert.Null(c.Treasure);
        Assert.Equal(ArtifactState.Broken, a.State);
    }

    [Fact]
    public void Glory_MakesRenown_ThatMostlyFadesWithIt()
    {
        var c = Someone();
        float before = c.Renown;
        var a = Give(Enchantment.Glory, c);
        Days(100, () => c.Renown > before + 10f);
        float height = c.Renown;
        Break(a);
        Assert.InRange(c.Renown, before, height - 5f);
    }

    [Fact]
    public void Love_LastsOnlyWhileTheArtifactIsHeld()
    {
        // Not everyone has a match nearby, so try people until someone falls in love.
        Artifact? a = null; Creature? bearer = null;
        foreach (var c in _sim.Creatures.All.Where(c => c.Species.IsSapient && c.IsAdult(_sim.Clock) && c.Treasure == null && c.PartnerId.IsNone).ToList())
        {
            var ring = Give(Enchantment.Love, bearer = c);
            for (int i = 0; i < 60 && ring.BelovedId.IsNone; i++) _sim.Enchantments.DailyUpdate();
            if (!ring.BelovedId.IsNone) { a = ring; break; }
            Break(ring);
        }
        Assert.NotNull(a);
        var beloved = _sim.FindCreature(a!.BelovedId)!;
        Assert.Equal(beloved.Id, bearer!.PartnerId);
        Assert.Equal(bearer.Id, beloved.PartnerId);
        Assert.True(beloved.Relationships.Opinion(bearer.Id) > 50f);
        Break(a);
        Assert.True(bearer.PartnerId.IsNone);
        Assert.True(beloved.PartnerId.IsNone);
        Assert.True(beloved.Relationships.Opinion(bearer.Id) < 20f);
        Assert.True(bearer.Relationships.Opinion(beloved.Id) > 50f); // only one of them was under a spell
    }

    [Fact]
    public void Shifting_ChangesTheKind_ButNotTheThing()
    {
        var a = Give(Enchantment.Shifting, Someone());
        Days(2000, () => a.Kind != ArtifactKind.Ring);
        Assert.Equal("the Test Ring", a.Name);
        Assert.True(a.IsMagicKnown);
        Assert.Contains(a.History, h => h.Text.Contains("no longer a ring but"));
    }

    [Fact]
    public void Blight_MakesItsBearerIll()
    {
        var c = Someone();
        var a = Give(Enchantment.Blight, c);
        Days(300, () => c.Status.Has(StatusKind.Wasting));
        Assert.True(a.Toll > 0);
    }

    [Theory]
    [InlineData(Enchantment.Power)]
    [InlineData(Enchantment.Confusion)]
    [InlineData(Enchantment.Greed)]
    public void SomeArtifacts_DriveTheirBearerMad_AndTheMadnessFadesWithoutThem(Enchantment magic)
    {
        var stages = new List<int>();
        _sim.Events.Subscribe<MadnessEvent>(e => stages.Add(e.Stage));
        // The wise can resist it, and family can take it away. Neither helps this one.
        var c = Someone(c => c.Abilities.Modifier(Ability.Wisdom) < 1 && c.PartnerId.IsNone);
        var a = Give(magic, c);
        Days(200, () => stages.Contains(2));
        Assert.Equal(new[] { 1, 1, 2 }, stages.Take(3));
        Assert.True(c.Obsession > 0.99f);
        Assert.True(a.IsMagicKnown);
        Break(a);
        Days(200, () => c.Obsession == 0f);
        Assert.Equal(0, c.ObsessionId);
    }

    [Fact]
    public void TheObsessed_KeepWhatTheyLongFor_OverAnythingFiner()
    {
        var c = Someone();
        var ring = Give(Enchantment.Greed, c);
        Days(200, () => c.Obsession > 0.5f);
        var crown = _sim.Artifacts.Registry.Create("the Finer Crown", ArtifactKind.Crown, "made for a test", 3, _sim.Clock.Tick);
        crown.AddFame(80f);
        _sim.Artifacts.Give(crown, c, ArtifactChange.Given, "given for a test");
        Assert.Same(ring, c.Treasure);
        _sim.Artifacts.Leave(ring, c.Position, false, "lost for a test");
        _sim.Artifacts.Give(crown, c, ArtifactChange.Given, "given for a test");
        _sim.Artifacts.Give(ring, c, ArtifactChange.Found, "found for a test");
        Assert.Same(ring, c.Treasure);
        Assert.NotEqual(c.Id, crown.HolderId);
    }

    [Fact]
    public void Battle_AddsAnEdge_ToAnything()
    {
        var registry = new ArtifactRegistry();
        Assert.Equal(0, registry.Create("the Dull Crown", ArtifactKind.Crown, "", 1, 0).Edge);
        Assert.Equal(2, registry.Create("the Red Crown", ArtifactKind.Crown, "", 1, 0, Enchantment.Battle).Edge);
        Assert.Equal(5, registry.Create("Oathedge", ArtifactKind.Sword, "", 3, 0, Enchantment.Battle).Edge);
    }

    [Fact]
    public void EveryEnchantment_CanBeDescribed()
        => Assert.All(Enum.GetValues<Enchantment>(), e => Assert.Equal(e == Enchantment.None, e.Describe().Length == 0));

    [Fact]
    public void HeroesMind_WhenTheirReasonIsToldWrong()
    {
        _sim.RunDays(2);
        var hero = Someone(c => _sim.Settlements.Get(c.SettlementId) != null && _sim.Creatures.All.Count(o => o.SettlementId == c.SettlementId && o.IsAdult(_sim.Clock)) > 3);
        var village = _sim.Settlements.Get(hero.SettlementId)!;
        var teller = Someone(c => c.SettlementId == village.Id && c != hero);
        TaleTwistedEvent? twisted = null;
        _sim.Events.Subscribe<TaleTwistedEvent>(e => { if (e.Shamed && e.Tale.HeroId == hero.Id) twisted = e; });
        _sim.Tales.Add(hero, new Deed("slew {0}", "a troll", "trolls", 1) { Motive = Motive.Kindness }, 100f);
        float opinion = hero.Relationships.Opinion(teller.Id);
        for (int i = 0; i < 500 && twisted == null; i++) _sim.Tales.Sing(village, teller);
        Assert.NotNull(twisted);
        Assert.Same(hero, twisted!.Upset);
        Assert.True(hero.Relationships.Opinion(teller.Id) < opinion);
        Assert.EndsWith("slew a troll, and asked for nothing in return", twisted.Tale.Truth);
    }
}
