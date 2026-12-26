using FantasySim.Simulation;
using FantasySim.Simulation.Behaviours;
using FantasySim.Simulation.Creatures;
using FantasySim.Simulation.Events;
using FantasySim.Simulation.History;
using FantasySim.Simulation.Saving;
using FantasySim.Simulation.Social;
using Groundwork.UtilityAI;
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

    private List<Creature> Adults(Settlement s) => _sim.Creatures.All.Where(c => c.SettlementId == s.Id && c.IsAlive && c.Species.Id == s.SpeciesId && c.IsAdult(_sim.Clock) && c.CaravanId == 0 && c.GangId == 0).ToList();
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

    private Creature Beast(string species, Creature near) => _sim.Factory.CreateFounder(_sim.Species.TryGet(species)!, near.Position, 8f);

    /// <summary>The last blow against a beast, or by one. Returns what the chronicle says about it.</summary>
    private string Told(Creature killer, Creature victim)
    {
        Hit(killer, victim);
        _sim.Combat.DealDamage(killer, victim, 9999f, "slain by " + killer.Label);
        return _sim.Chronicle.Entries.Last(e => e.Text.StartsWith(victim.Name + " ") && e.Text.Contains("slain by") || e.Text.Contains($" slew {victim.Label}")).Text;
    }

    /// <summary>Always hunting, and nothing else.</summary>
    private sealed class Hunting : IUtilityAction<CreatureContext>
    {
        public string Name => "Hunt";
        public float Score(CreatureContext context) => 1f;
        public void OnEnter(CreatureContext context) { }
        public ActionStatus Execute(CreatureContext context) => ActionStatus.Running;
        public void OnExit(CreatureContext context) { }
    }

    private static void Hunt(Creature beast, Creature prey)
    {
        beast.Brain = new UtilityBrain<CreatureContext>(new Hunting());
        beast.Brain.Update(null!);
        beast.TargetId = prey.Id;
    }

    [Fact]
    public void ABeastThatHunts_IsSaidToHaveDoneSo()
    {
        var hero = Adults(_ours)[0];
        var wolf = Beast("wolf", hero);
        Hunt(wolf, hero); // it has not landed a blow yet
        Assert.EndsWith($" The wolf had been hunting {hero.Name}.", Told(hero, wolf));
    }

    [Fact]
    public void WhoeverHelpsAgainstABeast_IsSaidToHaveDoneSo()
    {
        var (friend, helper) = (Adults(_ours)[0], Adults(_ours)[1]);
        var troll = Beast("troll", friend);
        Hunt(troll, friend);
        string line = Told(helper, troll);
        Assert.Contains(" slew the troll ", line); // the reason stays when the title and the weapon join the line
        Assert.EndsWith($". {helper.Name} had come to help {friend.Label}, whom the troll was hunting.", line);
    }

    [Fact]
    public void WhoeverIsKilledByABeast_HasAReasonToo()
    {
        var (first, second) = (Adults(_ours)[0], Adults(_ours)[1]);
        var troll = Beast("troll", first);
        Hunt(troll, first);
        Assert.Contains(" The troll was ", Told(troll, first));
        Assert.EndsWith($" The troll had already killed {first.Label}.", Told(Adults(_theirs)[0], troll)); // no friend of theirs, so not to help

        var bear = Beast("bear", second);
        Hit(second, bear);
        Assert.Contains($" {second.Name} had attacked it", Told(bear, second));
    }

    [Fact]
    public void AGuardian_KeepsBeastsAwayFromTheVillage_ButOnlyNearIt()
    {
        var guardian = Adults(_ours)[0];
        guardian.Calling = Calling.Warrior;
        guardian.Position = _ours.Center;
        var near = Beast("wolf", guardian);
        near.Activity = "sleeping";
        Assert.Contains($"near {_ours.Name}.", Told(guardian, near));

        guardian.Position = _theirs.Center;
        var far = Beast("wolf", guardian);
        Assert.True(_ours.Center.StepsTo(far.Position) > 12);
        Assert.EndsWith($"was slain by {guardian.FullName}.", Told(guardian, far));
    }

    private void Sleep(Creature c)
    {
        c.IsSleeping = true;
        c.Activity = "sleeping";
    }

    [Fact]
    public void Sleepers_WakeUpAtTheFirstBlow()
    {
        var hero = Adults(_ours)[0];
        var troll = Beast("troll", hero);
        troll.Species.SleepsThroughChance = 0f;
        Sleep(troll);
        _sim.Combat.Attack(hero, troll);
        Assert.False(troll.IsSleeping);
    }

    [Fact]
    public void AFewTrolls_NeverWakeUp()
    {
        var hero = Adults(_ours)[0];
        hero.Calling = Calling.Warrior;
        hero.Position = _ours.Center;
        var troll = Beast("troll", hero);
        Assert.Equal(0.02f, troll.Species.SleepsThroughChance);
        troll.Species.SleepsThroughChance = 1f;
        Sleep(troll);
        _sim.Combat.Attack(hero, troll);
        Assert.True(troll.IsSleeping);
        Assert.EndsWith($" {hero.Name} had found it asleep near {_ours.Name}, and it never woke up.", Told(hero, troll));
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
