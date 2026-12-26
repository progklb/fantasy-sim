using FantasySim.Diplomacy;
using FantasySim.Simulation;
using FantasySim.Simulation.Creatures;
using FantasySim.Simulation.Events;
using FantasySim.Simulation.Saving;
using FantasySim.Simulation.Social;
using Xunit;
using Sim = FantasySim.Simulation.Simulation;

namespace FantasySim.Tests;

/// <summary>The chronicle says why people did what they did, and only what is so.</summary>
public class MotiveFinderTests
{
    private Sim _sim = Sim.Create(SimulationConfig.Default(3));
    private readonly Settlement _a, _b;

    public MotiveFinderTests()
    {
        _sim.RunDays(3);
        (_a, _b) = (from a in _sim.Settlements.All
                    from b in _sim.Settlements.All
                    where a.Id != b.Id && Adults(a).Count >= 4 && Adults(b).Count >= 4 && a.ParentId != b.Id && b.ParentId != a.Id
                    select (a, b)).First();
        _sim.Species.SetRelation(_a.SpeciesId, _b.SpeciesId, 0f);
    }

    private List<Creature> Adults(Settlement s) => _sim.Creatures.All.Where(c => c.SettlementId == s.Id && c.IsAlive && c.IsAdult(_sim.Clock) && c.CaravanId == 0 && c.GangId == 0).ToList();
    private string Last => _sim.Chronicle.Entries.Last().Text;

    private string Ally()
    {
        _sim.Events.Publish(new PactEvent(_sim.Clock.Tick, PactChange.Allied, _a, _b, Adults(_a)[0]));
        return _sim.Chronicle.Entries.Last(e => e.Text.Contains("swore an alliance")).Text;
    }

    [Fact]
    public void Allies_AreSaidToHaveAReason_OnlyIfThereIsOne()
    {
        if (_a.SpeciesId != _b.SpeciesId) Assert.Equal($"{_a.Name} and {_b.Name} swore an alliance.", Ally());

        var (bride, groom) = (Adults(_a)[0], Adults(_b)[0]);
        _sim.Events.Publish(new PartnershipEvent(_sim.Clock.Tick, bride, groom, _a.Id, _b.Id));
        string wedding = $", because {bride.Label} of {_a.Name} had married {groom.Label} of {_b.Name}.";
        Assert.EndsWith(wedding, Ally());

        // It is remembered in a save.
        var file = new MemoryStream();
        WorldSave.Write(_sim, file);
        var loaded = WorldSave.Read(new MemoryStream(file.ToArray()));
        Assert.EndsWith(wedding, loaded.Motives.WhyAllied(loaded.Settlements.Find(_a.Id)!, loaded.Settlements.Find(_b.Id)!) + ".");

        var enemy = _sim.Settlements.All.First(s => s != _a && s != _b);
        _sim.Diplomacy.Ledger.DeclareWar(_a.Id, enemy.Id, "a poisoned well", _sim.Clock.Tick);
        _sim.Diplomacy.Ledger.DeclareWar(_b.Id, enemy.Id, "a poisoned well", _sim.Clock.Tick);
        Assert.EndsWith($" against {enemy.Name}, with whom they are both at war.", Ally());
    }

    [Fact]
    public void ACouple_RemembersWhoCameToHelp()
    {
        var (one, other, enemy) = (Adults(_a)[0], Adults(_a)[1], Adults(_b)[0]);
        _sim.Events.Publish(new AttackEvent(_sim.Clock.Tick, enemy, one, true, 1, "hits"));
        _sim.Events.Publish(new AttackEvent(_sim.Clock.Tick, other, enemy, true, 1, "hits"));
        Assert.Equal($" {other.Name} had come to help {one.Name} against {enemy.Label} a few days before.", _sim.Motives.HowTheyMet(one, other));
        Assert.Equal(_sim.Motives.HowTheyMet(one, other), _sim.Motives.HowTheyMet(other, one));
    }

    [Fact]
    public void WhoeverStealsSomethingBack_SaysHowItWasLost()
    {
        var (owner, thief, avenger) = (Adults(_a)[0], Adults(_b)[0], Adults(_a)[1]);
        var ring = _sim.Artifacts.Registry.Create("Testgleam", Legends.ArtifactKind.Ring, "made for a test", 1, _sim.Clock.Tick);
        ring.GiveTo(thief.Id, _sim.Clock.Tick, "stolen");
        _sim.Events.Publish(new ArtifactEvent(_sim.Clock.Tick, ArtifactChange.Stolen, ring, thief, "stolen", thief.Position, owner));
        _sim.Events.Publish(new HeistPlannedEvent(_sim.Clock.Tick, avenger, ring, _b, reclaiming: true));
        Assert.EndsWith($"to bring back Testgleam, which {thief.Label} had stolen from {owner.Label} a few days before.", Last);

        // Somebody who goes to get their own things back.
        _sim.Events.Publish(new HeistPlannedEvent(_sim.Clock.Tick, owner, ring, _b, reclaiming: true));
        Assert.EndsWith($"which {thief.Label} had stolen from them a few days before.", Last);

        avenger.Relationships.Adjust(thief.Id, -200f, _sim.Clock.Tick);
        _sim.Events.Publish(new HeistPlannedEvent(_sim.Clock.Tick, avenger, ring, _b, reclaiming: false));
        Assert.EndsWith($"to steal Testgleam from {thief.Label}, whom {avenger.Name} could not stand.", Last);
    }

    [Fact]
    public void WhatWasCarriedOffAfterABattle_WasNotTakenFromABody_IfItsOwnerLives()
    {
        var (owner, captain) = (Adults(_a)[0], Adults(_b)[0]);
        var ring = _sim.Artifacts.Registry.All.First();
        _sim.Artifacts.Give(ring, owner, ArtifactChange.Given, "given for a test");
        _sim.Artifacts.Give(ring, captain, ArtifactChange.Looted, "plundered for a test");
        _sim.Events.Publish(new HeistPlannedEvent(_sim.Clock.Tick, owner, ring, _b, reclaiming: true));
        Assert.EndsWith($"which {captain.Label} had carried off after a battle a few days before.", Last);
    }

    [Fact]
    public void ACalling_ComesFromAParent_OrFromATalent()
    {
        var youth = _sim.Creatures.All.First(c => c.Species.IsSapient && !c.MotherId.IsNone && _sim.Creatures.Get(c.MotherId) != null);
        var mother = _sim.Creatures.Get(youth.MotherId)!;
        mother.Calling = Calling.Warrior;
        Assert.Equal($", like {mother.Label}, their mother", _sim.Motives.WhyCalled(youth, Calling.Warrior, wasGuided: false));
        Assert.StartsWith(", because ", _sim.Motives.WhyCalled(youth, Calling.Rogue, wasGuided: true));
    }

    [Fact]
    public void TakingUpTheToolsOfTheDead_IsToldOnce()
    {
        var youth = Adults(_a)[0];
        _sim.Events.Publish(new CallingEvent(_sim.Clock.Tick, youth, Calling.Rogue));
        int lines = _sim.Chronicle.Entries.Count();
        _sim.Events.Publish(new FamilyMomentEvent(_sim.Clock.Tick, "footsteps", youth, $"{youth.Label} came of age and took down the old lockpicks", 2, youth.Position));
        Assert.Equal(lines, _sim.Chronicle.Entries.Count());
        Assert.Equal($"{youth.Label} came of age and took down the old lockpicks.", Last);
    }

    /// <summary>It only listens: with or without it, the same seed gives the same world.</summary>
    [Fact]
    public async Task TheWorld_IsTheSame_WithoutTheMotives()
    {
        static (List<string> World, List<string> Told) Live(bool explain)
        {
            var sim = Sim.Create(new SimulationConfig { Seed = 42, ExplainMotives = explain });
            sim.RunDays(42);
            return (sim.Creatures.All.Select(c => $"{c.Id} {c.Position} {c.HitPoints} {c.Renown} {c.PartnerId} {c.SettlementId} {c.Relationships.All.Sum(r => r.Opinion)}").ToList(), sim.Chronicle.Entries.Select(e => e.ToString()).ToList());
        }

        var with = Task.Run(() => Live(true));
        var without = Task.Run(() => Live(false));
        var (a, b) = (await with, await without);
        Assert.Equal(b.World, a.World);
        Assert.Equal(b.Told.Count, a.Told.Count);
        Assert.NotEqual(b.Told, a.Told);
    }
}
