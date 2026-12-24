using FantasySim.Simulation;
using FantasySim.Simulation.Creatures;
using FantasySim.Simulation.Events;
using FantasySim.Simulation.History;
using FantasySim.Simulation.Saving;
using FantasySim.Simulation.Social;
using Xunit;
using Sim = FantasySim.Simulation.Simulation;

namespace FantasySim.Tests;

/// <summary>The chronicle says what a killing was about, and only what is so.</summary>
public class FightRecorderTests
{
    private Sim _sim = Sim.Create(SimulationConfig.Default(3));
    private readonly Settlement _ours, _theirs;

    public FightRecorderTests()
    {
        _sim.RunDays(3);
        (_ours, _theirs) = (from a in _sim.Settlements.All
                            from b in _sim.Settlements.All
                            where a.Id != b.Id && a.SpeciesId != b.SpeciesId && Adults(a).Count >= 5 && Adults(b).Count >= 5
                            select (a, b)).First();
        // Nobody holds anything against anyone, unless a test says so.
        foreach (var a in Adults(_ours)) foreach (var b in Adults(_theirs)) { Feel(a, b, 0f); Feel(b, a, 0f); }
        _sim.Species.SetRelation(_ours.SpeciesId, _theirs.SpeciesId, 0f);
    }

    private List<Creature> Adults(Settlement s) => _sim.Creatures.All.Where(c => c.SettlementId == s.Id && c.IsAlive && c.IsAdult(_sim.Clock) && c.CaravanId == 0 && c.GangId == 0).ToList();
    private void Feel(Creature a, Creature b, float opinion) => a.Relationships.Adjust(b.Id, opinion - a.Relationships.Opinion(b.Id), _sim.Clock.Tick);
    private void Hit(Creature a, Creature b) => _sim.Events.Publish(new AttackEvent(_sim.Clock.Tick, a, b, true, 1, "hits"));

    /// <summary>The last blow. Returns what the chronicle says about it.</summary>
    private string Kill(Creature killer, Creature victim)
    {
        Hit(killer, victim);
        _sim.Combat.DealDamage(killer, victim, 9999f, "slain by " + killer.Label);
        return _sim.Chronicle.Entries.Last(e => e.Text.StartsWith(victim.Label) && e.Text.Contains("slain by")).Text;
    }

    [Fact]
    public void WhoeverComesToHelp_IsSaidToHaveDoneSo()
    {
        var (friend, helper, enemy) = (Adults(_ours)[0], Adults(_ours)[1], Adults(_theirs)[0]);
        Hit(enemy, friend);
        Assert.EndsWith($"{helper.Name} had come to help {friend.Label}, whom {enemy.Name} had attacked.", Kill(helper, enemy));
    }

    [Fact]
    public void WhoeverStartsAFight_IsSaidToHaveDoneSo()
    {
        var (attacker, defender) = (Adults(_theirs)[0], Adults(_ours)[0]);
        Hit(attacker, defender);
        Assert.EndsWith($"{attacker.Name} had attacked {defender.Name} first.", Kill(defender, attacker));
    }

    [Fact]
    public void Hatred_IsOnlyTheReason_WhenThereIsNoOther()
    {
        _sim.Species.SetRelation(_ours.SpeciesId, _theirs.SpeciesId, -0.8f);
        var (killer, first, second) = (Adults(_ours)[0], Adults(_theirs)[0], Adults(_theirs)[1]);
        Assert.Contains($"{killer.Name} attacked {first.Name} only because they were a", Kill(killer, first));
        Feel(killer, second, -50f);
        Assert.EndsWith($"{killer.Name} could not stand {second.Name}.", Kill(killer, second));
    }

    [Fact]
    public void Revenge_NamesWhoIsAvenged()
    {
        var killer = Adults(_ours)[0];
        var victim = Adults(_theirs).First(c => _sim.Creatures.Get(c.PartnerId) is { IsAlive: true });
        var widow = _sim.Creatures.Get(victim.PartnerId)!;
        Kill(killer, victim);
        _sim.RunDays(2); // the fight itself is over
        Assert.True(widow.IsAlive && killer.IsAlive);
        Feel(widow, killer, -60f);
        Assert.Contains($"{killer.Name} had killed {victim.Label}, the partner of {widow.Name}", Kill(widow, killer));
    }

    [Fact]
    public void ADeathInWar_NamesTheWar()
    {
        var (killer, victim) = (Adults(_ours)[0], Adults(_theirs)[0]);
        _sim.Diplomacy.Ledger.DeclareWar(_ours.Id, _theirs.Id, "a poisoned well", _sim.Clock.Tick);
        Assert.Contains($"was slain by {killer.FullName} in the war with {_ours.Name}", Kill(killer, victim));
    }

    [Fact]
    public void WithoutAKnownReason_NothingIsMadeUp()
    {
        var (killer, victim) = (Adults(_ours)[0], Adults(_theirs)[0]);
        Hit(killer, victim);
        Assert.Null(_sim.Fights.Describe(victim, killer));
    }

    [Fact]
    public void AVillage_RemembersWhoProtectedIt_AlsoAfterLoading()
    {
        var (friend, helper) = (Adults(_ours)[0], Adults(_ours)[1]);
        helper.Renown = 0f;
        foreach (var enemy in Adults(_theirs).Take(3)) { Hit(enemy, friend); Kill(helper, enemy); }
        string deeds = $"killed three people from {_theirs.Name} to protect their neighbours";
        Assert.Equal(deeds, _sim.Fights.DeedsOf(helper));

        var file = new MemoryStream();
        WorldSave.Write(_sim, file);
        _sim = WorldSave.Read(new MemoryStream(file.ToArray()));
        helper = _sim.Creatures.Get(helper.Id)!;
        Assert.Equal(deeds, _sim.Fights.DeedsOf(helper));

        helper.Renown = 500f; // known for something else by now
        Assert.Null(_sim.Fights.DeedsOf(helper));
    }

    [Fact]
    public void Nobody_AttacksAChild_HoweverMuchTheyHate()
    {
        _sim.Species.SetRelation(_ours.SpeciesId, _theirs.SpeciesId, -1f);
        var adult = Adults(_ours)[0];
        var child = _sim.Creatures.All.First(c => c.SettlementId == _theirs.Id && !c.IsAdult(_sim.Clock));
        var grown = Adults(_theirs)[0];
        Feel(adult, child, -100f);
        Feel(adult, grown, -100f);
        Assert.Equal(0f, Disposition.Hostility(_sim, adult, child));
        Assert.True(Disposition.Hostility(_sim, adult, grown) > 0f);
    }

    /// <summary>The recorder only listens: with or without it, the same seed gives the same world.</summary>
    [Fact]
    public async Task TheWorld_IsTheSame_WithoutTheRecorder()
    {
        static (List<string> World, List<string> Told, int Killings) Live(bool explain)
        {
            var sim = Sim.Create(new SimulationConfig { Seed = 42, ExplainFights = explain });
            var world = new List<string>();
            for (int day = 0; day < 35; day++)
            {
                sim.RunDays(1);
                world.AddRange(sim.Creatures.All.Select(c => $"{sim.Clock.Tick} {c.Id} {c.Position} {c.HitPoints} {c.Renown} {c.PartnerId} {c.SettlementId} {c.CurrentBehaviour} {c.Relationships.All.Sum(r => r.Opinion)}"));
            }
            world.AddRange(sim.Settlements.All.Select(s => $"{s.Name} {s.LeaderId}"));
            return (world, sim.Chronicle.Entries.Select(e => e.ToString()).ToList(), sim.Fights.Killings.Count);
        }

        var with = Task.Run(() => Live(true));
        var without = Task.Run(() => Live(false));
        var (a, b) = (await with, await without);
        Assert.Equal(b.World, a.World);
        Assert.Equal(b.Told.Count, a.Told.Count);
        Assert.NotEqual(b.Told, a.Told); // this world has killings to explain
        Assert.True(a.Killings > 0);
        Assert.Equal(0, b.Killings);
    }
}
