using System.Reflection;
using FantasySim.Legends;
using FantasySim.Simulation;
using FantasySim.Simulation.Ambitions;
using FantasySim.Simulation.Creatures;
using FantasySim.Simulation.Events;
using FantasySim.Simulation.Saving;
using FantasySim.Simulation.Social;
using FantasySim.Stats;
using Xunit;
using Sim = FantasySim.Simulation.Simulation;

namespace FantasySim.Tests;

/// <summary>What people want from life, what they do about it, and what that is worth in the world.</summary>
public class AmbitionTests
{
    private readonly Sim _sim;
    private readonly List<PlanStepEvent> _steps = new();
    private readonly List<AmbitionEndedEvent> _ends = new();
    private readonly Settlement _village;

    public AmbitionTests()
    {
        _sim = Sim.Create(Quiet(3));
        _sim.RunDays(3);
        _sim.Events.Subscribe<PlanStepEvent>(_steps.Add);
        _sim.Events.Subscribe<AmbitionEndedEvent>(_ends.Add);
        _village = _sim.Settlements.All.OrderByDescending(s => Adults(s).Count).First();
    }

    /// <summary>A world in which nobody wants anything unless a test says so.</summary>
    private static SimulationConfig Quiet(int seed)
    {
        var config = SimulationConfig.Default(seed);
        config.Tuning.Ambitions.Chance = 0f;
        return config;
    }

    private Creature Leader => _sim.Creatures.Get(_village.LeaderId)!;

    private List<Creature> Adults(Settlement s)
        => _sim.Creatures.All.Where(c => c.SettlementId == s.Id && c.IsAlive && c.IsAdult(_sim.Clock) && !c.IsElder(_sim.Clock) && c.Pregnancy == null && c.WarbandId == 0 && c.CaravanId == 0 && _sim.Ambitions.Of(c) == null).ToList();

    private Creature Somebody() => Adults(_village).First(c => c != Leader && !Disposition.IsKin(c, Leader));

    private static void Make(Creature c, string trait, float value)
        => typeof(Personality).GetField($"<{trait}>k__BackingField", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(c.Personality, value);

    /// <summary>Does the work of one step at once, wherever they are.</summary>
    private PlanStep Do(Creature c, Ambition a)
    {
        _sim.Ambitions.DailyUpdate();
        var step = a.Step!;
        while (step.State == PlanStepState.Doing && _sim.Ambitions.Work(a, c)) { }
        return step;
    }

    [Fact]
    public void AbilitiesGrowByTraining_AndTreasuresLendMore()
    {
        var c = Somebody();
        int born = c.OwnAbilities.Constitution, health = c.MaxHitPoints;
        for (int i = 0; i < 4; i++) c.Improve(Ability.Constitution);
        Assert.Equal(born + 4, c.Abilities.Constitution);
        Assert.Equal(4, c.Learned(Ability.Constitution));
        Assert.True(c.MaxHitPoints > health);

        int mind = c.Abilities.Intelligence;
        var staff = _sim.Artifacts.MakeToOrder(Adults(_village).First(o => o != c), c, Ability.Intelligence, 2, false, 0);
        Assert.Same(staff, c.Treasure);
        Assert.Equal(mind + 2, c.Abilities.Intelligence);
        Assert.Equal(mind, c.OwnAbilities.Intelligence);
    }

    [Fact]
    public void AMakerWhoKeepsTheirWork_HasIt_AndIsResented()
    {
        var c = Somebody();
        var maker = Adults(_village).First(o => o != c && o.Treasure == null);
        var work = _sim.Artifacts.MakeToOrder(maker, c, Ability.Strength, 3, true, 0);
        Assert.Same(work, maker.Treasure);
        Assert.Matches("would not give it away|kept it", work.History[0].Text);
    }

    [Fact]
    public void WhoeverHasTheVillageBehindThem_IsChosen_AndItIsToldOnce()
    {
        var c = Somebody();
        c.Renown = 500f;
        var a = _sim.Ambitions.Adopt(c, AmbitionKind.Lead, AmbitionCause.Nature, Leader.Id, _village.Id);
        var before = Leader;
        var step = Do(c, a);
        Assert.Equal(PlanStepKind.Challenge, step.Kind);
        Assert.Equal(PlanStepState.Done, step.State);
        Assert.Same(c, Leader);
        var lines = _sim.Chronicle.Entries.Where(e => e.Tick == _sim.Clock.Tick && e.Involves(c.Id) && e.Text.Contains(_village.Name)).Where(e => e.Topic != "AmbitionFormed").ToList();
        Assert.Contains("choose", Assert.Single(lines).Text);
        _sim.Ambitions.DailyUpdate();
        Assert.Equal(AmbitionState.Achieved, a.State);
        Assert.NotSame(before, Leader);
    }

    [Fact]
    public void Supporters_CountWhenAVillageChooses_AndLeaveWhoeverTheyComeToDislike()
    {
        var c = Somebody();
        var a = _sim.Ambitions.Adopt(c, AmbitionKind.Lead, AmbitionCause.Nature, Leader.Id, _village.Id);
        float alone = _sim.Settlements.StandingOf(_village, c).Total;
        var friend = Adults(_village).First(o => o != c && o != Leader);
        friend.Relationships.Adjust(c.Id, 30f, _sim.Clock.Tick);
        a.Support(friend.Id);
        Assert.True(_sim.Settlements.StandingOf(_village, c).Total > alone);

        friend.Relationships.Adjust(c.Id, -200f, _sim.Clock.Tick);
        _sim.Ambitions.DailyUpdate();
        Assert.Empty(_sim.Ambitions.SupportersOf(c));
    }

    [Fact]
    public void AVillageTakenByForce_HasANewLeader_AndTheOldOneHasNotForgotten()
    {
        var (c, old) = (Somebody(), Leader);
        Make(c, "Bravery", 1f);
        Make(old, "Bravery", 0f);
        for (int i = 0; i < 40; i++) c.Improve(Ability.Strength);
        var a = _sim.Ambitions.Adopt(c, AmbitionKind.Lead, AmbitionCause.Dislike, old.Id, _village.Id);
        a.Begin(new PlanStep(PlanStepKind.Duel, _sim.Clock.Tick, _sim.Clock.Tick + 100) { With = old.Id });
        _sim.Ambitions.Work(a, c);
        Assert.Same(c, Leader);
        Assert.Equal(AmbitionState.Achieved, a.State);
        Assert.Single(_sim.Chronicle.Entries, e => e.Tick == _sim.Clock.Tick && e.Involves(c.Id) && e.Involves(old.Id) && (e.Topic == "PlanStep" || e.Topic == "LeaderChanged"));
        // They stay in power for as long as people are afraid of them, and that is not for ever.
        Assert.Equal(15f, _sim.Settlements.StandingOf(_village, c).Support);
        Assert.Equal(0f, _sim.Settlements.StandingOf(_village, old).Support);
    }

    [Fact]
    public void ANecromancer_BindsTheDead_AndTheyComeWhenCalled()
    {
        var sim = Sim.Create(Quiet(3));
        sim.RunDays(56);
        var villages = sim.Settlements.All.Where(s => s.Population >= 8).OrderBy(s => s.Id).ToList();
        var target = villages[1];
        var c = sim.Creatures.All.First(o => o.SettlementId == villages[0].Id && o.IsAdult(sim.Clock) && o.Pregnancy == null);
        sim.Factory.ApplyCalling(c, Calling.Necromancer);
        var a = sim.Ambitions.Adopt(c, AmbitionKind.ArmyOfTheDead, AmbitionCause.War, village: target.Id);
        var dead = sim.Dead.Where(d => d.Species.IsSapient && !d.IsUndead && (d.DeathTick - d.BirthTick) / sim.Clock.TicksPerYear >= 18).Take(3).ToList();
        Assert.NotEmpty(dead);
        foreach (var d in dead) a.Support(d.Id);
        a.Begin(new PlanStep(PlanStepKind.March, sim.Clock.Tick, sim.Clock.Tick + 200) { Place = target.Center, Needed = 30f });
        sim.Ambitions.Work(a, c);
        sim.Run(1);
        var walking = sim.Creatures.All.Where(o => o.IsUndead && o.LeaderId == c.Id).ToList();
        Assert.Equal(dead.Select(d => d.Id).OrderBy(i => i), walking.Select(w => w.RaisedFrom).OrderBy(i => i));
        Assert.All(walking, w => Assert.StartsWith("the bones of ", w.Label));
        // Even they leave the children alone.
        var child = sim.Creatures.All.First(o => o.Species.IsSapient && !o.IsAdult(sim.Clock));
        Assert.All(walking, w => Assert.Equal(0f, Disposition.Hostility(sim, w, child)));
        // The village will never have them back.
        Assert.True(sim.Ambitions.IsShunnedBy(c, target));
        Assert.False(sim.Ambitions.IsShunnedBy(child, target));
    }

    [Fact]
    public void AHunt_EndsWithTheDeathOfThePrey_WhoeverStrikesTheBlow()
    {
        var c = Somebody();
        var beasts = _sim.Creatures.All.Where(b => b.IsAlive && b.Species.IsPredator && b.IsNamed && !b.Species.IsSapient).Take(2).ToList();
        var own = _sim.Ambitions.Adopt(c, AmbitionKind.Slay, AmbitionCause.Nature, prey: beasts[0].Id);
        _sim.Kill(beasts[0], "slain by " + c.Label, c);
        // Nobody had set out yet, so this was luck and not the hunt.
        Assert.Equal(AmbitionState.Overtaken, own.State);

        var hunt = _sim.Ambitions.Adopt(c, AmbitionKind.Slay, AmbitionCause.Nature, prey: beasts[1].Id);
        var friend = Adults(_village).First(o => o != c);
        hunt.Support(friend.Id);
        hunt.Begin(new PlanStep(PlanStepKind.Hunt, _sim.Clock.Tick, _sim.Clock.Tick + 200) { With = beasts[1].Id });
        Assert.True(_sim.Ambitions.IsPreyOf(friend, beasts[1]));
        _sim.Kill(beasts[1], "slain by " + friend.Label, friend);
        Assert.Equal(AmbitionState.Achieved, hunt.State);
    }

    [Fact]
    public void AForgottenTreasure_IsFoundByWhoeverAskedForIt()
    {
        var treasure = _sim.Artifacts.Registry.All.First(t => t.IsForgotten);
        var c = Somebody();
        var a = _sim.Ambitions.Adopt(c, AmbitionKind.FindTreasure, AmbitionCause.Nature, artifact: treasure.Id);
        for (int i = 0; i < 40 && a.State == AmbitionState.Pursued && c.Treasure != treasure; i++)
        {
            _sim.Ambitions.DailyUpdate();
            if (a.Step != null) Do(c, a);
        }
        if (a.State == AmbitionState.GivenUp) return; // nobody knew anything
        Assert.Same(treasure, c.Treasure);
        Assert.False(treasure.IsForgotten);
        Assert.Contains(_steps, s => s.Step.Kind == PlanStepKind.AskAround && s.Step.State == PlanStepState.Done);
    }

    [Fact]
    public void WhoeverHidATreasure_IsRememberedForIt_EvenAfterItIsFound()
    {
        var treasure = _sim.Artifacts.Registry.All.First();
        var (hider, finder) = (Adults(_village).First(), Adults(_village).Last());
        _sim.Artifacts.Give(treasure, finder, ArtifactChange.Found, "found for a test");
        _sim.Artifacts.Leave(treasure, hider.Position, true, "hidden for a test", hider);
        Assert.True(_sim.Artifacts.HasHidden(hider, treasure));
        Assert.False(_sim.Artifacts.HasHidden(finder, treasure));
        _sim.Artifacts.Give(treasure, finder, ArtifactChange.Found, "found for a test");
        Assert.True(_sim.Artifacts.HasHidden(hider, treasure));
    }

    [Theory]
    [InlineData(2)]
    [InlineData(5)]
    public void PeopleWantThingsForAReason_AndEveryAmbitionEndsOnce(int seed)
    {
        var config = SimulationConfig.Default(seed);
        config.Tuning.Ambitions.Chance = 0.2f;
        config.Tuning.Ambitions.Learning = 4f;
        var sim = Sim.Create(config);
        var ended = new List<Ambition>();
        sim.Events.Subscribe<AmbitionEndedEvent>(e => ended.Add(e.Ambition));
        sim.Events.Subscribe<AmbitionFormedEvent>(e =>
        {
            Assert.True(e.Person.IsAdult(sim.Clock) && e.Person.Species.IsSapient);
            if (sim.Artifacts.Registry.Get(e.Ambition.ArtifactId) is Artifact wanted) Assert.False(sim.Artifacts.HasHidden(e.Person, wanted));
            var about = sim.FindCreature(e.Ambition.AboutId);
            switch (e.Ambition.Cause)
            {
                case AmbitionCause.Bereaved: Assert.True(Disposition.IsKin(about!, e.Person) && !about!.IsAlive); break;
                case AmbitionCause.Dislike: Assert.True(e.Person.Relationships.Opinion(about!.Id) < 0f); break;
                case AmbitionCause.Envy: Assert.True(about!.CastingBonus > e.Person.CastingBonus); break;
                case AmbitionCause.Neighbour: Assert.False(about!.IsAlive); break;
            }
        });
        sim.RunDays(112);

        Assert.True(sim.Ambitions.All.Count > 10);
        Assert.Equal(ended.Count, ended.Distinct().Count());
        Assert.Equal(sim.Ambitions.All.Count(a => a.State != AmbitionState.Pursued), ended.Count);
        Assert.All(sim.Ambitions.All.Where(a => a.State == AmbitionState.Pursued), a => Assert.True(sim.Creatures.Get(a.HolderId)?.IsAlive));
        Assert.All(sim.Creatures.All, c => Assert.All(Enum.GetValues<Ability>(), b => Assert.InRange(c.Learned(b), 0, config.Tuning.Ambitions.MostLearned)));
        Assert.All(sim.Chronicle.Entries.Where(e => e.Topic is "AmbitionFormed" or "PlanStep" or "AmbitionEnded"), e =>
        {
            Assert.DoesNotContain("[", e.Text);
            Assert.DoesNotContain("  ", e.Text);
            Assert.EndsWith(".", e.Text);
        });

        // Whoever still wants something says so in their life story and to the front end.
        var someone = sim.Creatures.All.First(c => sim.Ambitions.Of(c)?.Step != null);
        var seen = sim.TakeSnapshot().Creatures.First(c => c.Id == someone.Id.Value);
        Assert.NotNull(seen.Wants);
        Assert.NotNull(seen.Plan);
        Assert.Contains(sim.Lives.Of(someone.Id)!.Now, l => l.StartsWith("Wants "));

        // And nothing of it is lost in a save.
        var file = new MemoryStream();
        WorldSave.Write(sim, file);
        var loaded = WorldSave.Read(new MemoryStream(file.ToArray()));
        Assert.Equal(sim.Ambitions.All.Select(a => (a.Kind, a.State, a.Steps.Count)), loaded.Ambitions.All.Select(a => (a.Kind, a.State, a.Steps.Count)));
        sim.RunDays(7);
        loaded.RunDays(7);
        Assert.Equal(sim.Ambitions.All.Select(a => (a.Kind, a.State, a.Steps.Count)), loaded.Ambitions.All.Select(a => (a.Kind, a.State, a.Steps.Count)));
    }
}
