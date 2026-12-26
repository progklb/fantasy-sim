using System.Reflection;
using FantasySim.Core;
using FantasySim.Diplomacy;
using FantasySim.Simulation;
using FantasySim.Simulation.Ambitions;
using FantasySim.Simulation.Creatures;
using FantasySim.Simulation.Events;
using FantasySim.Simulation.Rumours;
using FantasySim.Simulation.Saving;
using FantasySim.Simulation.Social;
using FantasySim.Stats;
using Xunit;
using Sim = FantasySim.Simulation.Simulation;

namespace FantasySim.Tests;

/// <summary>Those who want something for others: food for the hungry, an end to a war, or a home for someone who has none.</summary>
public class AmbitionHelpingTests
{
    private readonly Sim _sim;
    private readonly List<AmbitionEndedEvent> _ends = new();
    private readonly Settlement _home, _other;

    public AmbitionHelpingTests()
    {
        var config = SimulationConfig.Default(3);
        // Nobody wants anything unless a test says so.
        (config.Tuning.Ambitions.Chance, config.Tuning.Ambitions.Answer) = (0f, 0f);
        _sim = Sim.Create(config);
        _sim.RunDays(3);
        _sim.Events.Subscribe<AmbitionEndedEvent>(_ends.Add);
        var villages = _sim.Settlements.All.Where(s => !s.IsAbandoned).OrderByDescending(s => Adults(s).Count).ToList();
        (_home, _other) = (villages[0], villages[1]);
    }

    private long Now => _sim.Clock.Tick;
    private Creature Leader(Settlement s) => _sim.Creatures.Get(s.LeaderId)!;
    private List<Creature> Adults(Settlement s) => _sim.Creatures.All.Where(c => c.SettlementId == s.Id && c.IsAlive && c.IsAdult(_sim.Clock) && !c.IsElder(_sim.Clock) && c.Pregnancy == null && c.WarbandId == 0 && c.CaravanId == 0).ToList();
    private Creature Somebody(Settlement s, params Creature[] except) => Adults(s).First(c => c != Leader(s) && !except.Contains(c) && !Disposition.IsKin(c, Leader(s)) && _sim.Ambitions.Of(c) == null);

    private static void Make(Creature c, string trait, float value)
        => typeof(Personality).GetField($"<{trait}>k__BackingField", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(c.Personality, value);

    /// <summary>Someone who says yes, or no, whatever the dice say.</summary>
    private static void Decide(Creature leader, Creature asks, bool yes)
    {
        Make(leader, "Altruism", yes ? 1f : 0f);
        Make(leader, "Aggression", yes ? 0f : 1f);
        leader.Relationships.GetOrCreate(asks.Id).Opinion = yes ? 100f : -100f;
        if (yes) for (int i = 0; i < 60; i++) asks.Skills.Practice(Skill.Persuasion, 60f, asks.Abilities);
    }

    /// <summary>Does the work of one step at once, wherever they are. Null if there is nothing left to do.</summary>
    private PlanStep? Do(Creature c, Ambition a)
    {
        _sim.Ambitions.DailyUpdate();
        var step = a.Step;
        while (step?.State == PlanStepState.Doing && _sim.Ambitions.Work(a, c)) { }
        return step;
    }

    private Ambition Finish(Creature c, Ambition a)
    {
        for (int i = 0; i < 40 && a.State == AmbitionState.Pursued; i++) Do(c, a);
        return a;
    }

    private void Starve(Settlement s) => (s.HungryDays, s.LastHungryTick) = (3, Now);

    private float Fill(Settlement s)
    {
        _sim.Diplomacy.GiveFood(s, s.Population * 5f);
        return s.StoredFood = s.Population * 5f;
    }

    private Rumour Tell(RumourKind kind, Settlement where, Creature? who = null) => _sim.Rumours.Begin(kind, who, where.Id, new[] { where.Id, _home.Id })!;

    private Ambition Peace(Creature c, War? war = null)
    {
        var a = _sim.Ambitions.Adopt(c, AmbitionKind.MakePeace, AmbitionCause.Nature, village: _home.Id);
        (a.OtherVillageId, a.WarId) = (_other.Id, war?.Id ?? 0);
        return a;
    }

    // ---------------- News ----------------

    [Fact]
    public void NewsOfAFamine_MakesSomebodySetOut_AndWithoutItNobodyKnows()
    {
        foreach (var c in Adults(_home)) Make(c, "Altruism", 0.9f);
        _sim.Config.Tuning.Ambitions.Answer = 1f;
        Starve(_other);
        _sim.Ambitions.DailyUpdate();
        Assert.DoesNotContain(_sim.Ambitions.All, a => a.Kind == AmbitionKind.FeedVillage);

        Tell(RumourKind.Famine, _other);
        _sim.Ambitions.DailyUpdate();
        _sim.Ambitions.DailyUpdate();
        var plan = Assert.Single(_sim.Ambitions.All, a => a.Kind == AmbitionKind.FeedVillage); // one is enough
        Assert.Equal(_other.Id, plan.VillageId);
    }

    [Fact]
    public void News_IsNobodysDeed_AndIsForgottenWhenItIsNoLongerSo()
    {
        var gone = Somebody(_other);
        gone.SettlementId = 0;
        var rumour = Tell(RumourKind.Homeless, _other, gone);
        Assert.False(rumour.IsDeed);
        Assert.Equal(0f, _sim.Rumours.ReputationOf(gone.Id, _home.Id));
        Assert.Single(_sim.Rumours.NewsIn(_home.Id, RumourKind.Homeless));
        _sim.Settlements.Resettle(gone, _other);
        Assert.Empty(_sim.Rumours.NewsIn(_home.Id, RumourKind.Homeless));
    }

    // ---------------- Food ----------------

    [Fact]
    public void FoodForTheHungry_ComesOutOfAnotherLarder_AndIsRemembered()
    {
        var c = Somebody(_home);
        Starve(_other);
        float before = Fill(_home), had = _other.StoredFood;
        Decide(Leader(_home), c, true);
        var a = _sim.Ambitions.Adopt(c, AmbitionKind.FeedVillage, AmbitionCause.Nature, village: _other.Id);
        a.Promised = 8f;
        Finish(c, a);

        Assert.Equal(AmbitionState.Achieved, a.State);
        Assert.True(a.Given >= 8f);
        Assert.Equal(had + a.Given, _other.StoredFood, 0.01f);
        Assert.Contains(a.Steps, s => s.Kind == PlanStepKind.AskForFood);
        Assert.True(_home.StoredFood < before);
        Assert.True(_sim.Rumours.ReputationOf(c.Id, _other.Id) > 0f);
        Assert.Single(_sim.Rumours.KnownIn(_other.Id), h => h.Rumour.Kind == RumourKind.Relief && h.Rumour.DoneBy == c.Id);
    }

    [Fact]
    public void WhoeverIsRefused_AndIsBrave_TakesTheFoodAtNight()
    {
        var c = Somebody(_home);
        Make(c, "Bravery", 1f);
        Starve(_other);
        foreach (var s in _sim.Settlements.All) if (s != _home) s.StoredFood = 0f;
        Fill(_home);
        var a = _sim.Ambitions.Adopt(c, AmbitionKind.FeedVillage, AmbitionCause.Nature, village: _other.Id);
        a.Promised = 8f;
        for (int i = 0; i < 6 && !a.Tried(PlanStepKind.StealFood); i++)
        {
            Decide(Leader(_home), c, false);
            Do(c, a);
        }

        var theft = Assert.Single(a.Steps, s => s.Kind == PlanStepKind.StealFood);
        if (theft.State == PlanStepState.Done) Assert.True(a.Load > 0f || a.Given > 0f);
        else Assert.Equal(Hurt.Theft, Leader(_home).Relationships.Get(c.Id)!.Worst);
    }

    // ---------------- Peace ----------------

    [Fact]
    public void AWarEnds_WhenBothLeadersHaveAgreed()
    {
        var c = Somebody(_home);
        var war = _sim.Diplomacy.Ledger.DeclareWar(_home.Id, _other.Id, "a poisoned well", Now);
        Decide(Leader(_home), c, true);
        Decide(Leader(_other), c, true);
        var a = Peace(c, war);
        while (a.Supporters.Count == 0) Do(c, a);
        Assert.False(war.IsOver); // one of them is not enough
        Finish(c, a);

        Assert.True(war.IsOver);
        Assert.Equal(AmbitionState.Achieved, a.State);
        Assert.Contains(_sim.Chronicle.Entries, e => e.Topic == "Peace" && e.Text.Contains(c.Name));
        Assert.Single(_sim.Chronicle.Entries, e => e.Topic == "Peace");
        Assert.True(_sim.Rumours.ReputationOf(c.Id, _other.Id) > 0f);
        Assert.Equal("the Peacemaker", c.Epithet);
        Assert.Contains(_sim.Lives.Of(c.Id)!.Highlights, e => e.Entry!.Topic == "Peace");
    }

    [Fact]
    public void AQuarrel_IsSettledBeforeItBecomesAWar()
    {
        var c = Somebody(_home);
        var relation = _sim.Diplomacy.Ledger.Between(_home.Id, _other.Id);
        relation.Wrong(_home.Id, "a poisoned well", 40f, Now);
        Decide(Leader(_home), c, true);
        Decide(Leader(_other), c, true);
        var a = Finish(c, Peace(c));
        Assert.Equal(AmbitionState.Achieved, a.State);
        Assert.True(relation.Grudge(_home.Id) < 20f);
    }

    [Fact]
    public void APromiseOfPeace_IsGone_WhenSomebodyElseLeads_OrTheQuarrelBecomesAWar()
    {
        var c = Somebody(_home);
        _sim.Diplomacy.Ledger.Between(_home.Id, _other.Id).Wrong(_home.Id, "a poisoned well", 40f, Now);
        var a = Peace(c);
        a.Support(_home.LeaderId);
        _home.LeaderId = Somebody(_home, c).Id;
        _sim.Ambitions.DailyUpdate();
        Assert.Empty(a.Supporters);

        a.Support(_home.LeaderId);
        var war = _sim.Diplomacy.Ledger.DeclareWar(_home.Id, _other.Id, "stolen sheep", Now);
        _sim.Ambitions.DailyUpdate();
        Assert.Empty(a.Supporters);
        Assert.Equal((war.Id, "stolen sheep"), (a.WarId, a.Matter));
    }

    [Fact]
    public void WhoeverIsTooLateForPeace_IsNotGivenCreditForIt()
    {
        var c = Somebody(_home);
        var war = _sim.Diplomacy.Ledger.DeclareWar(_home.Id, _other.Id, "a poisoned well", Now);
        var a = Peace(c, war);
        _sim.Ambitions.DailyUpdate();
        _sim.Diplomacy.Ledger.MakePeace(war, WarOutcome.Stalemate, false, Now, Now + 500);
        _sim.Ambitions.DailyUpdate();
        Assert.Equal(AmbitionState.Overtaken, a.State);
        Assert.DoesNotContain(_sim.Rumours.KnownIn(_home.Id), h => h.Rumour.Kind == RumourKind.Peace);
    }

    // ---------------- A home ----------------

    [Fact]
    public void SomeoneWithoutAHome_IsFound_AndLivesInTheVillageAgain()
    {
        var c = Somebody(_home);
        var gone = Somebody(_other);
        gone.SettlementId = 0;
        Decide(gone, c, true);
        var a = _sim.Ambitions.Adopt(c, AmbitionKind.BringHome, AmbitionCause.Friend, gone.Id, _home.Id);
        a.PersonId = gone.Id;
        while (a.Count(PlanStepKind.Seek, PlanStepState.Done) == 0) Do(c, a);
        Assert.Equal(_home.Id, gone.SettlementId);
        Assert.Equal(AmbitionState.Pursued, a.State); // not before they are there

        gone.SettlementId = 0; // whoever loses their way is still welcome, and does not have to be asked again
        _sim.Creatures.Move(gone, _home.Center);
        Finish(c, a);
        Assert.Equal((AmbitionState.Achieved, _home.Id), (a.State, gone.SettlementId));
        Assert.Single(a.Steps, s => s.Kind == PlanStepKind.Seek);
    }

    [Fact]
    public void WhenTheyDie_NobodyLooksForThemAnyMore()
    {
        var c = Somebody(_home);
        var gone = Somebody(_other);
        gone.SettlementId = 0;
        var a = _sim.Ambitions.Adopt(c, AmbitionKind.BringHome, AmbitionCause.Friend, gone.Id, _home.Id);
        a.PersonId = gone.Id;
        _sim.Ambitions.DailyUpdate();
        _sim.Kill(gone, "a cold night");
        Assert.Equal(AmbitionState.Overtaken, a.State);
        Assert.Same(a, Assert.Single(_ends).Ambition);
    }

    // ---------------- Whole worlds ----------------

    [Fact]
    public void WhatTheyHaveInMind_IsSaved()
    {
        var c = Somebody(_home);
        var a = Peace(c, _sim.Diplomacy.Ledger.DeclareWar(_home.Id, _other.Id, "a poisoned well", Now));
        (a.Load, a.Given, a.Promised, a.HeardFrom) = (3f, 4f, 9f, Leader(_other).Id);
        _sim.Ambitions.DailyUpdate();
        using var stream = new MemoryStream();
        WorldSave.Write(_sim, stream);
        stream.Position = 0;
        var again = WorldSave.Read(stream);
        var b = again.Ambitions.Of(again.Creatures.Get(c.Id)!)!;
        Assert.Equal((a.OtherVillageId, a.WarId, a.Load, a.Given, a.Promised, a.HeardFrom), (b.OtherVillageId, b.WarId, b.Load, b.Given, b.Promised, b.HeardFrom));
        Assert.Equal((a.Step!.Kind, a.Step.VillageId), (b.Step!.Kind, b.Step.VillageId));
    }
}
