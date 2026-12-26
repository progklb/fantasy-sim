using System.Reflection;
using FantasySim.Diplomacy;
using FantasySim.Simulation;
using FantasySim.Simulation.Creatures;
using FantasySim.Simulation.Events;
using FantasySim.Simulation.Lore;
using FantasySim.Simulation.Saving;
using FantasySim.Simulation.Social;
using FantasySim.World.Structures;
using Xunit;
using Sim = FantasySim.Simulation.Simulation;

namespace FantasySim.Tests;

/// <summary>People leave because of each other, villages send people away, and neither side forgets it.</summary>
public class VillageDepartureTests
{
    private readonly Sim _sim = Sim.Create(SimulationConfig.Default(3));
    private readonly Settlement _village;

    public VillageDepartureTests()
    {
        _sim.RunDays(3);
        _village = _sim.Settlements.All.OrderByDescending(s => Adults(s).Count).First();
    }

    private long Now => _sim.Clock.Tick;
    private LooseEnds Ends => _sim.Families.LooseEnds;
    private string Last => _sim.Chronicle.Entries.Last().Text;
    private List<Creature> Adults(Settlement s) => _sim.Creatures.All.Where(c => c.SettlementId == s.Id && c.IsAlive && c.IsAdult(_sim.Clock) && c.WarbandId == 0 && c.CaravanId == 0 && c.QuestArtifactId == 0).ToList();
    private Creature Leader => _sim.Creatures.Get(_village.LeaderId)!;

    private static void Think(Creature a, Creature of, float opinion) => a.Relationships.GetOrCreate(of.Id).Opinion = opinion;
    private static void Make(Creature c, string trait, float value)
        => typeof(Personality).GetField($"<{trait}>k__BackingField", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(c.Personality, value);

    /// <summary>Two people who have nothing to do with the leader or with each other. The first has a partner in the village.</summary>
    private (Creature, Creature) Neighbours()
        => (from a in Adults(_village)
            from b in Adults(_village)
            where a != b && a != Leader && b != Leader && a.PartnerId != b.Id && a.PartnerId != Leader.Id && !Disposition.IsKin(a, b) && !Disposition.IsKin(a, Leader)
                && _sim.Creatures.Get(a.PartnerId)?.SettlementId == _village.Id
            select (a, b)).First();

    /// <summary>Everybody wants <paramref name="c"/> gone for what they did.</summary>
    private void Kill(Creature c, Creature victim)
    {
        _sim.Kill(victim, "slain by " + c.Label, c);
        foreach (var o in Adults(_village)) if (o != c && o.Id != c.PartnerId) Think(o, c, -60f);
    }

    private Creature Banish()
    {
        var (killer, victim) = Neighbours();
        Kill(killer, victim);
        Assert.True(_sim.Villages.Force(killer, "banished"));
        return killer;
    }

    // ---------------- Leaving ----------------

    [Fact]
    public void AQuarrel_CanFoundAVillage_AndTheSettlersStayThere()
    {
        var (one, other) = Neighbours();
        Think(one, other, -80f);
        Think(other, one, -80f);
        foreach (var o in Adults(_village).Where(o => o != one && o != other)) { Think(o, one, 60f); Think(o, other, 0f); }

        Assert.True(_sim.Villages.Force(one, "left over a quarrel"));
        var colony = _sim.Settlements.Get(one.SettlementId)!;
        Assert.Equal(_village.Id, colony.ParentId);
        Assert.Equal(one.Id, colony.LeaderId);
        Assert.Equal(_village.Id, other.SettlementId);
        string founded = _sim.Chronicle.Entries.Last(e => e.Text.Contains("founded by")).Text; // what they brought along with them comes after that
        Assert.Contains($"founded by {one.Label}, who led settlers out of {_village.Name}, because they and {other.Label} could no longer stand each other. ", founded);
        Assert.Contains($"because they would rather live with {one.Name} than with {other.Name}", founded);
        Assert.True(_sim.Diplomacy.Ledger.Between(colony.Id, _village.Id).Trust <= -20f);
        Assert.True(_sim.Influence.WontLiveIn(one, _village));

        // They have left empty houses behind, but that is no reason to go back.
        var settlers = Adults(colony);
        _sim.RunDays(5);
        Assert.DoesNotContain(settlers, c => c.IsAlive && c.SettlementId == _village.Id);
    }

    [Fact]
    public void WithoutFriends_SomeoneWhoLeaves_JoinsAnotherVillage()
    {
        var (one, other) = Neighbours();
        Assert.NotNull(_sim.Settlements.RefugeFor(one, _village));
        Think(one, other, -80f);
        Think(other, one, -80f);
        foreach (var o in Adults(_village).Where(o => o != one && o != other)) Think(o, one, 0f);

        Assert.True(_sim.Villages.Force(one, "left over a quarrel"));
        Assert.NotEqual(_village.Id, one.SettlementId);
        Assert.Equal(one.SettlementId, _sim.Creatures.Get(one.PartnerId)!.SettlementId);
        Assert.StartsWith($"{one.Label} left {_village.Name} to live in ", Last);
    }

    [Fact]
    public void WhoeverLeft_ComesBack_WhenTheOtherIsDead()
    {
        var (one, other) = Neighbours();
        var elsewhere = _sim.Settlements.All.First(s => s != _village && Adults(s).Count > 1 && s.Center.StepsTo(_village.Center) <= 50 && _sim.World.Map.RegionOf(s.Center) == _sim.World.Map.RegionOf(_village.Center));
        var end = Ends.Add(LooseEndKind.Left, one, other, null, Now);
        end.Thing = _village.Name;
        end.Reason = $"they and {other.Label} could no longer stand each other";
        _sim.Settlements.Resettle(one, elsewhere);
        Assert.Contains($"Left {_village.Name}, because they and {other.Label} could no longer stand each other.", _sim.Lives.Of(one.Id)!.Now);

        Wait(one, _sim.Clock.TicksPerYear);
        Assert.DoesNotContain("came back", _sim.Villages.Possible(one));
        _sim.Kill(other, "old age");
        Assert.True(_sim.Villages.Force(one, "came back"));
        Assert.Equal(_village.Id, one.SettlementId);
        Assert.Contains($"because of {other.Label}. {other.Name} is dead", Last);
        Assert.Null(Ends.Find(LooseEndKind.Left, one));
    }

    // ---------------- Being sent away ----------------

    [Fact]
    public void AKiller_IsSentAway_WithTheirPartner_AndNotLetBackIn()
    {
        var killer = Banish();
        var partner = _sim.Creatures.Get(killer.PartnerId)!;

        Assert.NotEqual(_village.Id, killer.SettlementId);
        Assert.Equal(killer.SettlementId, partner.SettlementId);
        Assert.Contains($"The people of {_village.Name} sent {killer.Label} away, because they had killed ", Last);
        Assert.Contains($"{partner.Label}, their partner, went with them", Last);
        Assert.Empty(_sim.Villages.Offences.Where(o => o.Who == killer.Id));
        Assert.True(killer.Relationships.Opinion(Leader.Id) <= -60f);

        var file = new MemoryStream();
        WorldSave.Write(_sim, file);
        var loaded = WorldSave.Read(new MemoryStream(file.ToArray()));
        Assert.True(loaded.Influence.WontLiveIn(loaded.FindCreature(killer.Id)!, loaded.Settlements.Get(_village.Id)!));

        _sim.RunDays(6);
        Assert.NotEqual(_village.Id, killer.SettlementId);
        Assert.NotEqual(_village.Id, partner.SettlementId);
    }

    [Fact]
    public void ALeader_WhoSparesTheirOwnChild_IsThoughtLessOf()
    {
        var (killer, victim) = Neighbours();
        typeof(Creature).GetProperty("MotherId")!.SetValue(killer, Leader.Id);
        Kill(killer, victim);
        var neighbour = Adults(_village).First(o => o != killer && o != Leader && !Disposition.IsKin(o, Leader));
        float before = neighbour.Relationships.Opinion(Leader.Id);

        Assert.DoesNotContain("banished", _sim.Villages.Possible(killer));
        Assert.True(_sim.Villages.Force(killer, "spared"));
        Assert.Equal(_village.Id, killer.SettlementId);
        Assert.True(neighbour.Relationships.Opinion(Leader.Id) < before);
    }

    [Fact]
    public void SomeoneWhomPeopleLike_IsNotSentAway()
    {
        var (killer, victim) = Neighbours();
        _sim.Kill(victim, "slain by " + killer.Label, killer);
        foreach (var o in Adults(_village)) if (o != killer) Think(o, killer, 40f);
        Assert.DoesNotContain("banished", _sim.Villages.Possible(killer));
    }

    [Fact]
    public void AnotherLeader_LetsTheExileComeHome()
    {
        var exile = Banish();
        if (exile.SettlementId == 0) _sim.Settlements.Resettle(exile, _sim.Settlements.All.First(s => s != _village));
        Make(exile, "Aggression", 0.2f);
        Make(Leader, "Altruism", 0.1f);
        Wait(exile, 2 * _sim.Clock.TicksPerYear);
        Assert.True(Reachable(exile));
        Assert.DoesNotContain("pardoned", _sim.Villages.Possible(exile));

        var next = Adults(_village).First(c => c != Leader);
        _village.LeaderId = next.Id;
        Think(next, exile, 0f);
        Assert.True(_sim.Villages.Force(exile, "pardoned"));
        Assert.Equal(_village.Id, exile.SettlementId);
        Assert.StartsWith($"{next.Label}, who leads {_village.Name} now, sent word to {exile.Label} that they could come home, two years after", Last);
        Assert.False(_sim.Influence.WontLiveIn(exile, _village));
    }

    [Fact]
    public void AnExile_WhoComesToLeadAnotherVillage_BringsTheGrudge()
    {
        var exile = Banish();
        var other = _sim.Settlements.All.First(s => s != _village);
        _sim.Settlements.Resettle(exile, other);
        foreach (var o in Adults(other)) o.Renown = 0f;
        exile.Renown = 900f;
        _sim.Settlements.ElectLeader(other);

        Assert.Equal(exile.Id, other.LeaderId);
        Assert.Contains(_sim.Diplomacy.Ledger.Between(other.Id, _village.Id).GrievancesOf(other.Id), g => g.Reason == $"the way {_village.Name} had treated {exile.FullName}");
        Assert.EndsWith($"{_village.Name} had sent {exile.Name} away a few days before, and {exile.Name} has not forgotten it.", Last);
    }

    private bool Reachable(Creature c) => _sim.Settlements.Get(c.SettlementId) is Settlement s && s.Center.StepsTo(_village.Center) <= 50 && _sim.World.Map.RegionOf(s.Center) == _sim.World.Map.RegionOf(_village.Center);

    /// <summary>As if it had all happened this long ago.</summary>
    private void Wait(Creature c, long ticks)
    {
        foreach (var end in Ends.Of(c)) typeof(LooseEnd).GetField("<Since>k__BackingField", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(end, Now - ticks - 1);
    }

    [Fact]
    public void Settlers_BringEnoughForAHouse_HoweverMuchFoodTheyCarry()
    {
        var settlers = Adults(_village).Take(4).ToList();
        foreach (var c in settlers) c.Inventory.AddFood(100f);

        Assert.NotNull(_sim.Settlements.SendSettlers(_village, settlers));
        Assert.All(settlers, c => Assert.True(c.Inventory.Wood >= StructureSpec.Of(StructureKind.Hut).WoodCost, $"{c.Name} has only {c.Inventory.Wood} wood."));
    }
}
