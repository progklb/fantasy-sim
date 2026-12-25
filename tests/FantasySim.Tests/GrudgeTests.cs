using FantasySim.Simulation;
using FantasySim.Simulation.Creatures;
using FantasySim.Simulation.Lore;
using FantasySim.Simulation.Saving;
using FantasySim.Simulation.Social;
using Xunit;
using Sim = FantasySim.Simulation.Simulation;

namespace FantasySim.Tests;

/// <summary>Who resents whom in a village, and why.</summary>
public class GrudgeTests
{
    private readonly Sim _sim = Sim.Create(SimulationConfig.Default(3));
    private readonly Settlement _village;
    private readonly Creature _leader, _a, _b;

    public GrudgeTests()
    {
        _sim.RunDays(3);
        _village = _sim.Settlements.All.OrderByDescending(s => Adults(s).Count).First();
        _leader = _sim.Creatures.Get(_village.LeaderId)!;
        var others = Adults(_village).Where(c => c != _leader && c.PartnerId != _leader.Id && !Disposition.IsKin(c, _leader)).ToList();
        _a = others[0];
        _b = others.First(c => c != _a && !Disposition.IsKin(c, _a));
        foreach (var c in _sim.Creatures.All) foreach (var r in c.Relationships.All) r.Opinion = 0f;
    }

    private long Now => _sim.Clock.Tick;
    private List<Creature> Adults(Settlement s) => _sim.Creatures.All.Where(c => c.SettlementId == s.Id && c.IsAlive && c.IsAdult(_sim.Clock)).ToList();

    [Fact]
    public void AGrudge_ComesWithItsReason_AndThoseAgainstTheLeaderComeFirst()
    {
        _a.Relationships.Adjust(_b.Id, -90f, Now, hurt: Hurt.Theft);
        _b.Relationships.Adjust(_leader.Id, -15f, Now, hurt: Hurt.Blow);

        var page = _sim.Grudges.Of(_village.Id)!;
        Assert.Equal(_leader, page.Leader);
        Assert.Equal(1, page.AgainstTheLeader);
        Assert.Equal(new[] { (_b, _leader), (_a, _b) }, page.Inside.Select(g => (g.Who, g.Whom)));
        Assert.Equal($"{_leader.Name} attacked them a few days ago.", Assert.Single(page.Inside[0].Reasons));
        Assert.Equal($"Caught {_b.Name} stealing food a few days ago.", Assert.Single(page.Inside[1].Reasons));
        Assert.Equal("hates", page.Inside[1].Feeling);
    }

    [Fact]
    public void TheWorstThing_IsRemembered_UntilItIsForgiven()
    {
        _a.Relationships.Adjust(_b.Id, -60f, Now, hurt: Hurt.Killing, about: _leader.Id);
        _a.Relationships.Adjust(_b.Id, -8f, Now, hurt: Hurt.Quarrel);
        Assert.Equal(Hurt.Killing, _a.Relationships.Get(_b.Id)!.Worst);

        _a.Relationships.Adjust(_b.Id, 100f, Now);
        _a.Relationships.Adjust(_b.Id, -45f, Now, hurt: Hurt.Quarrel);
        Assert.Equal(Hurt.Quarrel, _a.Relationships.Get(_b.Id)!.Worst);
    }

    [Fact]
    public void WhatTheChronicleTold_IsTheReason()
    {
        _sim.Events.Publish(new Simulation.Events.NewsEvent(Now, $"{_b.Label} sold {_a.Label} a kettle with a hole in it.", 2, _a.Position));
        _a.Relationships.Adjust(_b.Id, -30f, Now);
        Assert.Equal($"A few days ago: {_b.Name} sold {_a.Name} a kettle with a hole in it.", Assert.Single(Assert.Single(_sim.Grudges.Of(_village.Id)!.Inside).Reasons));
    }

    [Fact]
    public void Secrets_AreOnThePage_AndNotAmongTheGrudges()
    {
        _sim.Families.LooseEnds.Add(LooseEndKind.Vow, _a, _b, _leader, Now, isKnown: false);
        var page = _sim.Grudges.Of(_village.Id)!;
        Assert.Contains(page.Secrets, s => s.StartsWith($"{_a.FullName} does not know that {_b.FullName} killed {_leader.FullName}"));
        Assert.Empty(page.Inside);
    }

    [Fact]
    public void Grudges_SurviveSaving_AndReadingThemChangesNothing()
    {
        _a.Relationships.Adjust(_b.Id, -45f, Now, hurt: Hurt.Theft);
        var file = new MemoryStream();
        WorldSave.Write(_sim, file);
        var loaded = WorldSave.Read(new MemoryStream(file.ToArray()));
        Assert.Equal(Text(_sim), Text(loaded));

        for (int day = 0; day < 10; day++)
        {
            foreach (var s in _sim.Settlements.All) _sim.Grudges.Of(s.Id);
            _sim.RunDays(1);
            loaded.RunDays(1);
        }
        Assert.Equal(_sim.Chronicle.Entries.Select(e => e.ToString()), loaded.Chronicle.Entries.Select(e => e.ToString()));
    }

    private static List<string> Text(Sim sim)
        => sim.Settlements.All.Select(s => sim.Grudges.Of(s.Id)!).SelectMany(p => p.Inside.Concat(p.Outward).Concat(p.Inward))
            .Select(g => $"{g.Who.FullName} {g.Feeling} {g.Whom.FullName}: {string.Join(" ", g.Reasons)}").ToList();
}
