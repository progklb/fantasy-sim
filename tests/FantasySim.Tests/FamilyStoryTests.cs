using System.Text.RegularExpressions;
using FantasySim.Core;
using FantasySim.Simulation;
using FantasySim.Simulation.Creatures;
using FantasySim.Simulation.Events;
using FantasySim.Simulation.Lore;
using FantasySim.Simulation.Social;
using Xunit;
using Xunit.Abstractions;
using Sim = FantasySim.Simulation.Simulation;

namespace FantasySim.Tests;

/// <summary>What happens in families: it needs a cause that is really so, leaves something changed, and is remembered.</summary>
public class FamilyStoryTests
{
    private readonly ITestOutputHelper _output;
    private readonly Sim _sim = Sim.Create(SimulationConfig.Default(3));
    private readonly List<FamilyMomentEvent> _moments = new();
    private readonly List<string> _chronicle = new();

    public FamilyStoryTests(ITestOutputHelper output)
    {
        _output = output;
        _sim.RunDays(3);
        _sim.Events.Subscribe<FamilyMomentEvent>(_moments.Add);
        _sim.Chronicle.EntryAdded += e => _chronicle.Add(e.Text);
    }

    private long Now => _sim.Clock.Tick;
    private LooseEnds Ends => _sim.Families.LooseEnds;
    private IEnumerable<Creature> People => _sim.Creatures.All.Where(c => c.IsAlive && c.Species.IsSapient && c.IsAdult(_sim.Clock));
    private Creature? Partner(Creature c) => _sim.Creatures.Get(c.PartnerId);
    private IEnumerable<string> Stories(string key) => _moments.Where(m => m.Key.Split(' ')[0] == key).Select(m => m.Story);

    /// <summary>A married woman, her husband, and a neighbour she could have a child with.</summary>
    private (Creature Mother, Creature Husband, Creature Lover) Triangle()
        => (from w in People where w.Sex == Sex.Female && w.Pregnancy == null
            let h = Partner(w) where h != null
            from l in People where l.Sex == Sex.Male && l != h && l.Species == w.Species && h.Species == w.Species && l.FamilyName != h.FamilyName && !Disposition.IsKin(l, w) && !Disposition.IsKin(l, h)
            select (w, h, l)).First();

    private Creature GiveBirth(Creature mother, Creature father)
    {
        mother.Pregnancy = new Pregnancy(father.Id, father.Genome, father.Species, Now, Now);
        Creature? child = null;
        using var _ = Listen<BirthEvent>(e => child = e.Children[0]);
        _sim.Reproduction.GiveBirth(mother);
        _sim.Step();
        return child!;
    }

    private IDisposable Listen<T>(Action<T> handler) where T : SimEvent
    {
        bool on = true;
        _sim.Events.Subscribe<T>(e => { if (on) handler(e); });
        return new Stop(() => on = false);
    }

    private sealed record Stop(Action Do) : IDisposable { public void Dispose() => Do(); }

    [Fact]
    public void AnAffair_ComesOutOnce_AndEndsInOneWay()
    {
        var (wife, husband, lover) = Triangle();
        husband.Position = wife.Position;
        for (int i = 0; i < 200; i++) if (wife.PartnerId == husband.Id && husband.IsAlive && lover.IsAlive) _sim.Families.Betray(wife, lover, husband);
        Assert.InRange(Stories("affair").Count(), 1, 2); // a murder is told in two parts
        Assert.True(husband.Relationships.Opinion(lover.Id) < 0f);
    }

    [Fact]
    public void AChildOfAnAffair_IsRaisedByTheHusband_UntilTheyFindOut()
    {
        var (wife, husband, lover) = Triangle();
        Ends.Add(LooseEndKind.Affair, wife, lover, husband, Now, isKnown: false);
        var child = GiveBirth(wife, lover);
        Assert.Equal(husband.FamilyName, child.FamilyName);
        Assert.Equal(lover.Id, child.FatherId);
        Assert.Contains(_chronicle, s => s.Contains($"born to {wife.Label} and {husband.Label}")); // nobody says it out loud
        Assert.Equal(husband, _sim.Families.Guardian(child));
        Assert.True(Disposition.IsCloseBlood(child, husband));
        Assert.Contains($"Does not know that {child.Label} is the child of {lover.Label}", Api(husband).Unfinished);

        var grown = Grown(child);
        Assert.True(_sim.Families.Force(grown, "parentage"));
        Assert.Null(Ends.Find(LooseEndKind.Parentage, grown));
        Assert.Contains(Stories("parentage"), s => s.Contains(lover.Label));
    }

    /// <summary>Lets the years pass for one person only.</summary>
    private Creature Grown(Creature child)
    {
        typeof(Creature).GetField("<BirthTick>k__BackingField", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!
            .SetValue(child, Now - _sim.Clock.YearsToTicks(child.Species.MaturityYears + 1f));
        return child;
    }

    private FantasySim.Simulation.Api.CreatureSnapshot Api(Creature c) => _sim.TakeSnapshot().Creatures.First(s => s.Id == c.Id.Value);

    [Fact]
    public void AVow_IsKept_OrLetGo_ButNeverForgotten()
    {
        int kept = 0;
        foreach (var avenger in People.Where(c => c.Pregnancy == null && Partner(c) != null).Take(12).ToList())
        {
            var dead = Partner(avenger);
            var killer = People.FirstOrDefault(k => k != avenger && k != dead && dead != null && k.Species != avenger.Species && k.Position.StepsTo(avenger.Position) <= 50 && !Disposition.IsKin(k, avenger));
            if (dead == null || killer == null || !avenger.IsAlive || !dead.IsAlive || Ends.Find(LooseEndKind.Vow, avenger) != null) continue;
            _sim.Kill(dead, "slain by " + killer.Label, killer);
            if (Ends.Find(LooseEndKind.Vow, avenger) is null) Ends.Add(LooseEndKind.Vow, avenger, killer, dead, Now);
            _moments.Clear();
            _sim.RunDays(11);
            avenger.HitPoints = avenger.MaxHitPoints;
            if (!avenger.IsAlive || !killer.IsAlive || !_sim.Families.Force(avenger, "vengeance " + killer.Id.Value)) continue;
            kept++;
            Assert.Null(Ends.Find(LooseEndKind.Vow, avenger, killer));
            Assert.Contains(_moments, m => m.Key is ("avenged" or "forgave" or "spared" or "beaten") && m.Story.Contains(dead.Label));
        }
        Assert.True(kept >= 2, $"only {kept} vows could be tried");
    }

    [Fact]
    public void AParentWhoStayedAway_CanBeVisited()
    {
        var c = People.First(p => p.Personality.Altruism > 0.5f && People.Any(o => o != p && o.SettlementId == p.SettlementId));
        var parent = People.First(o => o != c && o.SettlementId == c.SettlementId);
        Ends.Add(LooseEndKind.Estranged, c, parent, null, Now - 2 * _sim.Clock.TicksPerYear);
        c.Relationships.Adjust(parent.Id, -100f, Now);
        Assert.True(_sim.Families.Force(c, "reconciled"));
        Assert.Null(Ends.Find(LooseEndKind.Estranged, c));
        Assert.True(c.Relationships.Opinion(parent.Id) > -50f);
        Assert.Contains(Stories("reconciled"), s => s.Contains("two years"));
    }

    [Fact]
    public void Orphans_AreTakenIn_AndBelongToTheirNewFamily()
    {
        var (mother, father, _) = Triangle();
        var child = GiveBirth(mother, father);
        _sim.Kill(father, "plague");
        _sim.Step();
        _sim.Kill(mother, "plague");
        var guardian = _sim.Families.Guardian(child);
        Assert.NotNull(guardian);
        Assert.True(guardian!.IsAlive);
        Assert.Equal(guardian.SettlementId, child.SettlementId);
        Assert.True(Disposition.IsCloseBlood(guardian, child)); // they are family now
        Assert.Contains(Stories("taken"), s => s.Contains(child.Name) && s.Contains(guardian.Name));
    }

    [Fact]
    public void WhoeverLovedInSilence_IsRemembered_WhenTheyMarryAfterAll()
    {
        var (a, first, b) = Triangle();
        Ends.Add(LooseEndKind.Flame, b, a, first, Now - 3 * _sim.Clock.TicksPerYear);
        if (Partner(b) is Creature old) Kinship.Part(b, old);
        _sim.Kill(first, "plague");
        _sim.Step();
        foreach (var (x, y) in new[] { (a, b), (b, a) }) x.Relationships.Adjust(y.Id, 100f, Now);
        for (int i = 0; i < 60 && !Stories("waited").Any(); i++)
        {
            Kinship.Part(a, b);
            Ends.Add(LooseEndKind.Flame, b, a, first, Now - 3 * _sim.Clock.TicksPerYear);
            _sim.Reproduction.BondIfFree(a, b);
        }
        Assert.Contains(Stories("waited"), s => s.Contains("three years") && s.Contains("in the ground"));
        Assert.Null(Ends.Find(LooseEndKind.Widowed, a));
    }

    [Fact]
    public void TheDeathOfARabbit_IsNotHistory()
    {
        _sim.Kill(_sim.Creatures.All.First(c => c.Species.Is("rabbit")), "starvation");
        Assert.Empty(_chronicle);
        var person = People.First(c => c.PartnerId.IsNone == false);
        var partner = Partner(person)!;
        _sim.Kill(person, "plague");
        Assert.Contains(_chronicle, s => s.Contains("leaving " + partner.Name));
    }

    /// <summary>Gives everyone a secret, a quarrel or a promise from years ago, so that all of them can come to an end.</summary>
    private void LeaveThingsUnfinished()
    {
        long before = Now - 3 * _sim.Clock.TicksPerYear;
        var everyone = _sim.Creatures.All.Where(c => c.Species.IsSapient && !c.IsInfant(_sim.Clock)).ToList();
        var kinds = new[] { LooseEndKind.Affair, LooseEndKind.Parentage, LooseEndKind.Vow, LooseEndKind.Estranged, LooseEndKind.Widowed, LooseEndKind.Stepchild, LooseEndKind.Jealous, LooseEndKind.UntilGrown };
        for (int i = 0; i < everyone.Count; i++)
        {
            var c = everyone[i];
            var others = everyone.Where(o => o != c && o.SettlementId == c.SettlementId && o.IsAdult(_sim.Clock) && !Disposition.IsKin(o, c)).ToList();
            if (others.Count < 2) continue;
            var (kind, other, about) = (kinds[i % kinds.Length], others[0], others[1]);
            if (kind is LooseEndKind.Affair or LooseEndKind.UntilGrown && Partner(c) is null) continue;
            if (kind == LooseEndKind.Affair) Ends.Add(kind, Partner(c)!, other, c, before, isKnown: false);
            else if (kind == LooseEndKind.UntilGrown) Ends.Add(kind, c, Partner(c)!, about, before);
            else if (kind == LooseEndKind.Vow && _sim.Dead.FirstOrDefault(d => d.Species.IsSapient) is Creature dead) Ends.Add(kind, c, other, dead, before, isKnown: i % 16 < 8);
            else if (kind == LooseEndKind.Widowed) Ends.Add(kind, c, _sim.Dead.First(d => d.Species.IsSapient), null, before);
            else Ends.Add(kind, c, other, about, before, isKnown: kind != LooseEndKind.Parentage);
        }
    }

    /// <summary>Lets a few generations live, then lets everything happen that still can, and reads what the chronicle says about it.</summary>
    [Fact]
    public void EveryStory_ReadsWell_AndBreaksNothing()
    {
        _sim.RunYears(4);
        for (int round = 0; round < 3; round++)
        {
            LeaveThingsUnfinished();
            foreach (var c in _sim.Creatures.All.Where(c => c.Species.IsSapient).ToList())
                foreach (var key in _sim.Families.Possible(c))
                    if (c.IsAlive) _sim.Families.Force(c, key);
            _sim.RunDays(20);
        }
        foreach (var g in _moments.GroupBy(m => m.Key).OrderBy(g => g.Key)) _output.WriteLine($"{g.Key} ({g.Count()}): {g.Last().Story}");
        foreach (var m in _moments)
        {
            Assert.Matches(new Regex("^[A-Z].*[^ .,]$"), m.Story);
            Assert.DoesNotContain("  ", m.Story);
            Assert.DoesNotContain("..", m.Story);
            Assert.DoesNotContain(" ,", m.Story);
        }
        int kinds = _moments.Select(m => m.Key).Distinct().Count();
        Assert.True(kinds >= 25, $"only {kinds} different moments were told");
    }
}
