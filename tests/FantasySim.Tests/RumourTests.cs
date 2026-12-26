using FantasySim.Economy;
using FantasySim.Simulation;
using FantasySim.Simulation.Creatures;
using FantasySim.Simulation.Events;
using FantasySim.Simulation.Rumours;
using FantasySim.Simulation.Saving;
using FantasySim.Simulation.Social;
using FantasySim.Simulation.Trade;
using Xunit;
using Sim = FantasySim.Simulation.Simulation;

namespace FantasySim.Tests;

/// <summary>A village only knows what somebody has told it, and acts on what it knows.</summary>
public class RumourTests
{
    private readonly Sim _sim;
    private readonly List<RumourEvent> _news = new();
    private readonly Settlement _here, _there;

    public RumourTests()
    {
        _sim = Sim.Create(Plain());
        _sim.RunDays(3);
        _sim.Events.Subscribe<RumourEvent>(_news.Add);
        var villages = _sim.Settlements.All.Where(s => !s.IsAbandoned).OrderByDescending(s => Adults(s).Count).ToList();
        (_here, _there) = (villages[0], villages[1]);
    }

    /// <summary>A world in which everyone tells what they know, and gets it right.</summary>
    private static SimulationConfig Plain(WorldSystems systems = WorldSystems.All)
    {
        var config = new SimulationConfig { Seed = 3, Systems = systems };
        (config.Tuning.Rumours.Talk, config.Tuning.Rumours.Mistakes) = (1f, 0f);
        return config;
    }

    private long Now => _sim.Clock.Tick;
    private RumourSystem Rumours => _sim.Rumours;
    private List<Creature> Adults(Settlement s) => _sim.Creatures.All.Where(c => c.SettlementId == s.Id && c.IsAlive && c.IsAdult(_sim.Clock) && c.WarbandId == 0 && c.CaravanId == 0).ToList();
    private Creature Leader(Settlement s) => _sim.Creatures.Get(s.LeaderId)!;
    private Creature Somebody(Settlement s, params Creature[] except)
        => Adults(s).First(c => c != Leader(s) && !except.Contains(c) && c.PartnerId != s.LeaderId && !Disposition.IsKin(c, Leader(s)) && !except.Any(o => Disposition.IsKin(c, o) || c.PartnerId == o.Id));

    /// <summary>Something happens in <see cref="_here"/>, and everybody there sees it.</summary>
    private Rumour Happen(RumourKind kind, Creature by, Creature? victim = null) => Rumours.Begin(kind, by, _here.Id, new[] { _here.Id }, victim)!;

    private Caravan SetOut(Settlement from, Settlement to, Creature master)
    {
        var caravan = new Caravan(9000 + (int)master.Id.Value, from.Id, to.Id, Bargain.Gift(new[] { new Lot(StandardGoods.Food, 5f, 1f) }), false, new TradeRoute(from.Id, to.Id), master.Id, Now);
        caravan.MemberIds.Add(master.Id);
        return caravan;
    }

    private void Trade(Caravan caravan, Creature master)
        => _sim.Events.Publish(new CaravanTradedEvent(Now, caravan, _sim.Settlements.Get(caravan.HomeId)!, _sim.Settlements.Get(caravan.HostId)!, master, caravan.Plan.Exports, new List<Lot>(), false, false));

    /// <summary>A trader takes the news from <see cref="_here"/> to <see cref="_there"/>.</summary>
    private Creature Carry(params Creature[] except)
    {
        var master = Somebody(_here, except);
        foreach (var o in except) master.Relationships.GetOrCreate(o.Id).Opinion = 0f;
        Trade(SetOut(_here, _there, master), master);
        return master;
    }

    [Fact]
    public void NobodyKnows_UntilSomebodyMakesTheTrip()
    {
        var villain = Somebody(_here);
        var rumour = Happen(RumourKind.Killing, villain, Somebody(_here, villain));
        Assert.Contains(Rumours.KnownIn(_here.Id), h => h.Rumour == rumour);
        Assert.DoesNotContain(Rumours.KnownIn(_there.Id), h => h.Rumour == rumour);

        var trader = Carry(villain);
        var heard = Rumours.KnownIn(_there.Id).Single(h => h.Rumour == rumour);
        Assert.Equal((trader.Id, _here.Id, villain.Id, false), (heard.TellerId, heard.FromVillage, heard.Believed, heard.IsWrong));
        Assert.True(Rumours.ReputationOf(villain.Id, _there.Id) < 0f);
    }

    [Fact]
    public void TradersBringNewsHome_ButNotIfTheyAreLost()
    {
        var villain = Somebody(_here);
        var rumour = Happen(RumourKind.Theft, villain, Somebody(_here, villain));
        var (lost, safe) = (Somebody(_there), Adults(_there).Last(c => c != Somebody(_there)));

        var first = SetOut(_there, _here, lost);
        Trade(first, lost);
        _sim.Events.Publish(new CaravanLostEvent(Now, first, _there, _here));
        _sim.Events.Publish(new CaravanReturnedEvent(Now, first, _there));
        Assert.DoesNotContain(Rumours.KnownIn(_there.Id), h => h.Rumour == rumour);

        var second = SetOut(_there, _here, safe);
        Trade(second, safe);
        Assert.DoesNotContain(Rumours.KnownIn(_there.Id), h => h.Rumour == rumour); // they are still on the road
        _sim.Events.Publish(new CaravanReturnedEvent(Now, second, _there));
        Assert.Contains(Rumours.KnownIn(_there.Id), h => h.Rumour == rumour);
    }

    [Fact]
    public void AVillage_RefusesAVillain_ItHasHeardOf()
    {
        var villain = Somebody(_here);
        Happen(RumourKind.ArmyOfTheDead, villain);
        Assert.False(Rumours.Refuses(villain, _there));
        Carry(villain);
        Assert.True(Rumours.Refuses(villain, _there));

        Rumours.OnTurnedAway(villain, _there, null);
        Rumours.OnTurnedAway(villain, _there, null); // they only try once
        var e = Assert.Single(_news, n => n.Outcome == RumourOutcome.TurnedAway);
        Assert.Equal((villain, _there), (e.Person, e.Village));
        Assert.Contains(villain.Name, _sim.Chronicle.Entries.Last(x => x.Topic == "Rumour").Text);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AVillainWhoIsFoundOut_HasToLeave(bool withVillageStories)
    {
        var sim = Sim.Create(Plain(withVillageStories ? WorldSystems.All : WorldSystems.All & ~WorldSystems.VillageStories));
        sim.RunDays(3);
        var news = new List<RumourEvent>();
        sim.Events.Subscribe<RumourEvent>(news.Add);
        var villages = sim.Settlements.All.Where(s => !s.IsAbandoned).OrderByDescending(s => s.Id == _here.Id).ThenByDescending(s => s.Id == _there.Id).ToList();
        var (from, to) = (villages[0], villages[1]);
        List<Creature> In(Settlement s) => sim.Creatures.All.Where(c => c.SettlementId == s.Id && c.IsAlive && c.IsAdult(sim.Clock)).ToList();
        var leader = sim.Creatures.Get(to.LeaderId)!;
        var villain = In(to).First(c => c != leader && c.PartnerId != leader.Id && !Disposition.IsKin(c, leader));
        leader.Relationships.GetOrCreate(villain.Id).Opinion = 0f;
        var trader = In(from).First(c => !Disposition.IsKin(c, villain));
        sim.Rumours.Begin(RumourKind.ArmyOfTheDead, villain, from.Id, new[] { from.Id });

        var caravan = new Caravan(9000, from.Id, to.Id, Bargain.Gift(new[] { new Lot(StandardGoods.Food, 5f, 1f) }), false, new TradeRoute(from.Id, to.Id), trader.Id, sim.Clock.Tick);
        caravan.MemberIds.Add(trader.Id);
        sim.Events.Publish(new CaravanTradedEvent(sim.Clock.Tick, caravan, from, to, trader, caravan.Plan.Exports, new List<Lot>(), false, false));

        Assert.Single(news, n => n.Outcome == RumourOutcome.SentAway && n.Person == villain);
        Assert.NotEqual(to.Id, villain.SettlementId);
    }

    [Fact]
    public void AFriendKeepsQuiet_AndLosesTrustWhenItComesOut()
    {
        var villain = Somebody(_there);
        var rumour = Happen(RumourKind.Theft, villain, Somebody(_here));
        var friend = Somebody(_here);
        friend.Relationships.GetOrCreate(villain.Id).Opinion = 80f;
        Trade(SetOut(_here, _there, friend), friend);
        Assert.DoesNotContain(Rumours.KnownIn(_there.Id), h => h.Rumour == rumour);

        _sim.Settlements.Resettle(friend, _there);
        var neighbour = Adults(_there).First(c => c != friend && c != villain && !Disposition.IsKin(c, friend) && c.PartnerId != friend.Id);
        float before = neighbour.Relationships.Opinion(friend.Id);
        Carry(villain, friend);
        Assert.Equal(friend, Assert.Single(_news, n => n.Silent != null).Silent);
        Assert.True(neighbour.Relationships.Opinion(friend.Id) < before);
    }

    [Fact]
    public void AFamily_LearnsWhoKilledOneOfThem()
    {
        var killer = Somebody(_here);
        var victim = Somebody(_here, killer);
        var mourner = Somebody(_there);
        mourner.MotherId = victim.Id;
        Happen(RumourKind.Killing, killer, victim);
        Assert.True(mourner.Relationships.Opinion(killer.Id) > -40f);

        Carry(killer, victim);
        Assert.Equal(mourner, Assert.Single(_news, n => n.Outcome == RumourOutcome.KinLearned).Mourner);
        var bond = mourner.Relationships.Get(killer.Id)!;
        Assert.True(bond.Opinion <= -40f);
        Assert.Equal((Hurt.Killing, victim.Id), (bond.Worst, bond.HurtAbout));
    }

    [Fact]
    public void TheWrongPerson_IsClearedByTheRightNews()
    {
        var villain = Somebody(_here);
        var wronged = Somebody(_there);
        var rumour = Happen(RumourKind.Theft, villain, Somebody(_here, villain));
        Carry(villain);
        var heard = Rumours.KnownIn(_there.Id).Single(h => h.Rumour == rumour);
        (heard.Believed, heard.Mistake) = (wronged.Id, Mistake.SoundsAlike);
        Assert.True(Rumours.ReputationOf(wronged.Id, _there.Id) < 0f);

        Carry(villain);
        Assert.False(heard.IsWrong);
        Assert.Equal(0f, Rumours.ReputationOf(wronged.Id, _there.Id));
        Assert.Equal(wronged, Assert.Single(_news, n => n.Outcome == RumourOutcome.PutRight).Person);
    }

    [Fact]
    public void Heroes_AreLookedUpTo_AndDeedsAreForgottenInTheEnd()
    {
        var hero = Somebody(_here);
        Happen(RumourKind.Relief, hero);
        Happen(RumourKind.Relief, hero);
        Carry(hero);
        Assert.True(Rumours.StandingOf(hero, _there) > 0f);
        Assert.Equal(0f, Rumours.StandingOf(hero, _here)); // they saw it for themselves

        _sim.Config.Tuning.Rumours.Memory = 0.0001f;
        _sim.RunDays(1);
        Assert.Equal(0f, Rumours.ReputationOf(hero.Id, _there.Id));
    }

    [Fact]
    public void WhatPeopleKnow_IsSaved()
    {
        var villain = Somebody(_here);
        Happen(RumourKind.ArmyOfTheDead, villain);
        Carry(villain);
        using var stream = new MemoryStream();
        WorldSave.Write(_sim, stream);
        stream.Position = 0;
        var again = WorldSave.Read(stream);

        var heard = again.Rumours.KnownIn(_there.Id).Single(h => h.Believed == villain.Id);
        Assert.Same(again.Rumours.All.Single(r => r.Id == heard.Rumour.Id), heard.Rumour);
        Assert.True(again.Rumours.Refuses(again.Creatures.Get(villain.Id)!, again.Settlements.Get(_there.Id)!));
    }

    [Fact]
    public void WithoutTheSystem_NobodyHearsAnything()
    {
        var sim = Sim.Create(Plain(WorldSystems.All & ~WorldSystems.Rumours));
        sim.RunDays(28);
        Assert.Empty(sim.Rumours.All);
    }
}
