using System.Text.RegularExpressions;
using FantasySim.Legends;
using FantasySim.Simulation;
using FantasySim.Simulation.Creatures;
using FantasySim.Simulation.Events;
using FantasySim.Simulation.Social;
using Xunit;
using Xunit.Abstractions;
using Sim = FantasySim.Simulation.Simulation;

namespace FantasySim.Tests;

/// <summary>The things magical artifacts do to people's lives. Each needs something that is really so, and leaves something changed.</summary>
public class MagicMomentTests
{
    private readonly ITestOutputHelper _output;
    private readonly Sim _sim = Sim.Create(SimulationConfig.Default(3));
    private readonly List<string> _stories = new();

    public MagicMomentTests(ITestOutputHelper output)
    {
        _output = output;
        _sim.RunDays(3);
        _sim.Chronicle.EntryAdded += e => _stories.Add(e.Text);
    }

    private Artifact Make(Enchantment magic, ArtifactKind kind = ArtifactKind.Ring) => _sim.Artifacts.Registry.Create("Testgleam" + _sim.Artifacts.Registry.All.Count, kind, "made for a test", 1, _sim.Clock.Tick, magic);
    private void Give(Artifact a, Creature to) => _sim.Artifacts.Give(a, to, ArtifactChange.Given, "given for a test");
    private IEnumerable<Creature> People => _sim.Creatures.All.Where(c => c.IsAlive && c.Species.IsSapient && c.IsAdult(_sim.Clock));

    /// <summary>Tries people until the moment is possible for one of them, and lets it happen.</summary>
    private (Artifact, Creature) Happen(Enchantment magic, string key, Action<Artifact, Creature>? prepare = null, Func<Creature, bool>? where = null, ArtifactKind kind = ArtifactKind.Ring)
    {
        foreach (var c in People.Where(c => c.Treasure == null && (where == null || where(c))).ToList())
        {
            var a = Make(magic, kind);
            Give(a, c);
            prepare?.Invoke(a, c);
            _stories.Clear();
            if (_sim.Enchantments.Force(a, c, key)) return (a, c);
            if (c.IsAlive) _sim.Artifacts.Break(a, c.Position, "broken for a test");
        }
        throw new Xunit.Sdk.XunitException($"nobody could have the moment '{key}'");
    }

    [Fact]
    public void ThePlague_IsNoMatchForLongLife()
    {
        var (a, c) = Happen(Enchantment.LongLife, "plague", (_, c) => c.Status.Apply(StatusKind.Diseased, _sim.Clock.Tick + 500));
        Assert.False(c.Status.Has(StatusKind.Diseased));
        Assert.True(a.IsMagicKnown);
        Assert.Contains(_stories, s => s.Contains("asking for breakfast"));
    }

    [Fact]
    public void LongLife_CanBeGivenToTheDying()
    {
        var (a, c) = Happen(Enchantment.LongLife, "gift", (a, c) =>
        {
            for (int i = 0; i < 20; i++) _sim.Enchantments.DailyUpdate();
            if (_sim.Creatures.Get(c.PartnerId) is { Treasure: null } p) p.HitPoints = 1f;
        }, c => c.Personality.Altruism > 0.45f && !c.PartnerId.IsNone && _sim.Creatures.Get(c.PartnerId) is { } p && p.Position.StepsTo(c.Position) <= 12);
        Assert.Equal(c.PartnerId, a.HolderId);
        Assert.True(_sim.Creatures.Get(c.PartnerId)!.HitPoints > 1f);
        Assert.Equal(0f, a.Lent); // the giver has paid back every borrowed day
    }

    [Fact]
    public void Love_CanBeConfessed()
    {
        // Two people who are together only because of the ring.
        var (a, c) = Happen(Enchantment.Love, "confessed", (a, c) => a.BelovedId = c.PartnerId, c => !c.PartnerId.IsNone && c.Personality.Altruism > 0.5f);
        Assert.True(a.BelovedId.IsNone);
        Assert.True(a.IsMagicKnown);
        var beloved = _sim.Creatures.Get(a.HolderId)!;
        bool stayed = c.PartnerId == beloved.Id;
        Assert.Contains(_stories, s => s.Contains(stayed ? "and stayed with" : "has not spoken to them since"));
        Assert.Equal(stayed, beloved.PartnerId == c.Id);
    }

    [Fact]
    public void Love_CanTakeSomeoneWhoIsNotFree()
    {
        var (a, c) = Happen(Enchantment.Love, "stolen heart", where: c => c.PartnerId.IsNone && c.Personality.Altruism <= 0.5f);
        var stolen = _sim.Creatures.Get(a.BelovedId)!;
        Assert.Equal(c.Id, stolen.PartnerId);
        Assert.Contains(People, o => o.Relationships.Opinion(c.Id) <= -100f); // whoever was left behind
    }

    [Fact]
    public void Love_NeverTakesAChildSomeoneBroughtUp()
    {
        var (a, c) = Happen(Enchantment.Love, "stolen heart", where: c => c.PartnerId.IsNone && c.Personality.Altruism <= 0.5f);
        var stolen = _sim.Creatures.Get(a.BelovedId)!;
        Kinship.Part(stolen, c);
        a.BelovedId = default;
        foreach (var o in People.Where(o => o != c).ToList()) Kinship.Adopt(c, o, 60f);
        Assert.False(_sim.Enchantments.Force(a, c, "stolen heart"));
        _sim.Reproduction.BondIfFree(c, stolen);
        Assert.True(c.PartnerId.IsNone);
    }

    [Fact]
    public void Glory_CanEndAWar()
    {
        var villages = _sim.Settlements.All.Take(2).ToList();
        var war = _sim.Diplomacy.Ledger.DeclareWar(villages[0].Id, villages[1].Id, "a test", _sim.Clock.Tick);
        war.RecordVictory(villages[0].Id);
        Happen(Enchantment.Glory, "peace", where: c => c.SettlementId == villages[0].Id);
        Assert.False(_sim.Diplomacy.Ledger.AtWar(villages[0].Id, villages[1].Id));
    }

    [Fact]
    public void Glory_CanMakeALeader_WhoIsNothingWithoutIt()
    {
        var (a, c) = Happen(Enchantment.Glory, "acclaimed", (a, _) => a.Lent = 10f);
        var village = _sim.Settlements.Get(c.SettlementId)!;
        Assert.Equal(c.Id, village.LeaderId);
        c.Renown = 0f;
        _sim.Artifacts.Break(a, c.Position, "broken for a test");
        Assert.NotEqual(c.Id, village.LeaderId);
        Assert.Contains(_stories, s => s.Contains("could not say why they had ever followed them"));
    }

    [Fact]
    public void Songs_CanMakePeaceBetweenNeighbours()
    {
        Creature x = null!, y = null!;
        Happen(Enchantment.Inspiration, "reconciled", (_, c) =>
        {
            var near = People.Where(o => o != c && o.SettlementId == c.SettlementId && o.Position.StepsTo(c.Position) <= 14).Take(2).ToList();
            if (near.Count < 2) return;
            (x, y) = (near[0], near[1]);
            x.Relationships.Adjust(y.Id, -200f, _sim.Clock.Tick);
            y.Relationships.Adjust(x.Id, -200f, _sim.Clock.Tick);
        });
        Assert.True(x.Relationships.Opinion(y.Id) > -40f);
        Assert.True(y.Relationships.Opinion(x.Id) > -40f);
    }

    [Fact]
    public void AMakerWhoLosesTheirInspiration_FallsSilent_AndLongsForIt()
    {
        var c = People.First(c => c.Treasure == null);
        var a = Make(Enchantment.Inspiration);
        Give(a, c);
        a.Lent = 3f;
        _sim.Artifacts.Leave(a, c.Position, true, "hidden for a test");
        Assert.Equal(a.Id, c.ObsessionId);
        Assert.Contains(_stories, s => s.Contains("has not sung, carved or painted anything since"));
    }

    [Fact]
    public void ABlade_CanSaveItsBearer_AndTurnOnWhoeverHeldItBefore()
    {
        var two = People.Where(c => c.Treasure == null).Take(3).ToList();
        var a = Make(Enchantment.Battle, ArtifactKind.Sword);
        Give(a, two[0]);
        Give(a, two[1]);
        two[1].HitPoints = 1f;
        _sim.Kill(two[2], "slain for a test", two[1]);
        Assert.True(two[1].HitPoints > 1f);
        Assert.Contains(_stories, s => s.Contains("moved by itself"));
        _sim.Step(); // else it would look as if it had just been taken from the body
        _sim.Kill(two[0], "slain for a test", two[1]);
        Assert.Contains(_stories, s => s.Contains("who had once carried it"));
    }

    [Fact]
    public void TheWrongPerson_IsBlamedForABlight_AndClearedWhenItIsFound()
    {
        var (a, c) = Happen(Enchantment.Blight, "blamed", (a, _) => a.Toll = 3);
        var blamed = _sim.Creatures.Get(a.MarkedId)!;
        Assert.Contains(_stories, s => s.Contains("poisoned the well"));
        a.IsMagicKnown = true;
        Assert.True(_sim.Enchantments.Force(a, c, "cleared"));
        Assert.True(a.MarkedId.IsNone);
        Assert.Contains(_stories, s => s.Contains(blamed.Label));
    }

    [Fact]
    public void SomeoneWhoLosesFamilyToABlight_DestroysIt()
    {
        var c = People.First(c => c.Treasure == null && c.Personality.Altruism > 0.35f && _sim.Creatures.Get(c.PartnerId)?.Position.StepsTo(c.Position) <= 12);
        var a = Make(Enchantment.Blight);
        Give(a, c);
        _sim.Kill(_sim.Creatures.Get(c.PartnerId)!, "a wasting sickness");
        Assert.Equal(ArtifactState.Broken, a.State);
    }

    [Theory]
    [InlineData(Enchantment.Power)]
    [InlineData(Enchantment.Confusion)]
    [InlineData(Enchantment.Greed)]
    public void TheWise_CanThrowItAway(Enchantment magic)
    {
        var (a, c) = Happen(magic, "resisted", (a, c) => { c.ObsessionId = a.Id; c.Obsession = 0.6f; });
        Assert.Null(c.Treasure);
        Assert.NotEqual(ArtifactState.Held, a.State);
        Assert.True(c.Obsession < 0.35f);
    }

    [Fact]
    public void TheMurdered_AreRemembered()
    {
        var free = People.Where(c => c.Treasure == null).ToList();
        var victim = free[0];
        var a = Make(Enchantment.Shifting);
        Give(a, victim);
        var killer = free.First(c => c != victim && !FantasySim.Simulation.Social.Disposition.IsKin(c, victim));
        var next = free.First(c => c != victim && c != killer && !FantasySim.Simulation.Social.Disposition.IsKin(c, killer));
        _sim.Artifacts.Leave(a, victim.Position, true, "hidden for a test");
        _sim.Kill(victim, "slain for a test", killer);
        Give(a, next);
        Assert.True(_sim.Enchantments.Force(a, next, "dreamed"));
        Assert.True(next.Relationships.Opinion(killer.Id) < -50f);
        Assert.Contains(_stories, s => s.Contains(victim.Label) && s.Contains(killer.Label));
    }

    /// <summary>Lets everything that can happen to anyone happen, one after the other, and reads what the chronicle says about it.</summary>
    [Fact]
    public void EveryMoment_ReadsWell_AndBreaksNothing()
    {
        _sim.RunYears(2);
        var seen = new SortedDictionary<string, string>();
        foreach (var magic in Enum.GetValues<Enchantment>().Where(e => e != Enchantment.None))
            foreach (var c in People.Where(c => c.Treasure == null).Take(60).ToList())
            {
                if (!c.IsAlive || c.Treasure != null) continue;
                var a = Make(magic, (ArtifactKind)(_made++ % 12));
                Give(a, c);
                if (c.Treasure != a) continue;
                a.Lent = magic == Enchantment.LongLife ? 2f * _sim.Clock.TicksPerYear : 10f;
                a.Toll = 6;
                a.IsMagicKnown = c.Id.Value % 2 == 0;
                if (magic.Maddens()) { c.ObsessionId = a.Id; c.Obsession = 0.9f; }
                if (magic == Enchantment.Shifting) a.Reshape(ArtifactKind.Crown, _sim.Clock.Tick, "changed for a test");
                if (magic == Enchantment.Love && c.Id.Value % 3 != 0) a.BelovedId = c.PartnerId;
                foreach (var key in _sim.Enchantments.Possible(a, c))
                {
                    if (!c.IsAlive || c.Treasure != a) break;
                    _stories.Clear();
                    if (!_sim.Enchantments.Force(a, c, key)) continue;
                    Assert.NotEmpty(_stories);
                    foreach (var s in _stories)
                    {
                        Assert.Matches(new Regex("^[A-Z].*[^ .]\\.$"), s);
                        Assert.DoesNotContain("  ", s);
                        Assert.DoesNotContain("..", s);
                    }
                    seen.TryAdd(magic + " " + key.Split(' ')[0], string.Join(" / ", _stories));
                }
                if (c.Treasure == a) _sim.Artifacts.Break(a, c.Position, "broken for a test");
            }
        foreach (var (key, story) in seen) _output.WriteLine($"{key}: {story}");
        Assert.True(seen.Count >= 30, $"only {seen.Count} different moments were possible");
        _sim.RunDays(28); // and life goes on
    }

    private int _made;
}
