using System.Reflection;
using FantasySim.Core;
using FantasySim.Legends;
using FantasySim.Simulation;
using FantasySim.Simulation.Ambitions;
using FantasySim.Simulation.Creatures;
using FantasySim.Simulation.Dragons;
using FantasySim.Simulation.Events;
using FantasySim.Simulation.Rumours;
using FantasySim.Simulation.Saving;
using FantasySim.Simulation.Social;
using FantasySim.Stats;
using FantasySim.World.Structures;
using Xunit;
using Sim = FantasySim.Simulation.Simulation;

namespace FantasySim.Tests;

/// <summary>A dragon that sleeps, wakes, burns villages, takes what it is given, and can be killed.</summary>
public class DragonTests
{
    private readonly Sim _sim;
    private readonly List<DragonEvent> _events = new();
    private readonly Creature _dragon;
    private readonly Terror _terror;

    public DragonTests()
    {
        var config = SimulationConfig.Default(3);
        (config.Tuning.Ambitions.Chance, config.Tuning.Ambitions.Answer) = (0f, 0f);
        // It sleeps unless a test wakes it, and nobody pays it unless a test wants them to.
        (config.Tuning.Dragons.WakingChance, config.Tuning.Dragons.ThiefChance, config.Tuning.Dragons.Tribute) = (0f, 0f, -10f);
        _sim = Sim.Create(config);
        _sim.RunDays(3);
        _sim.Events.Subscribe<DragonEvent>(_events.Add);
        _dragon = _sim.Creatures.All.Single(c => c.Species.Is("dragon"));
        _terror = _sim.Dragons.Of(_dragon)!;
    }

    private List<Settlement> Villages => _sim.Settlements.All.Where(s => s.Population >= 8).OrderBy(s => s.Center.StepsTo(_terror.Lair)).ToList();
    private Creature Grown(Settlement s, params Creature[] except) => _sim.Creatures.All.First(c => c.SettlementId == s.Id && c.IsAlive && c.IsAdult(_sim.Clock) && !c.IsElder(_sim.Clock) && c.Pregnancy == null && !except.Contains(c));
    private Creature Leader(Settlement s) => _sim.Creatures.Get(s.LeaderId)!;

    private static void Make(Creature c, string trait, float value)
        => typeof(Personality).GetField($"<{trait}>k__BackingField", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(c.Personality, value);

    private DragonEvent? RunUntil(DragonChange change, int days)
    {
        int before = _events.Count;
        for (int h = 0; h < days * 24; h++)
        {
            _sim.Step();
            if (_events.Skip(before).FirstOrDefault(e => e.Change == change) is { } e) return e;
        }
        return null;
    }

    private void Wake(Creature? thief = null) => _sim.Dragons.Wake(_dragon, _terror, thief == null ? WakeReason.Hunger : WakeReason.Theft, thief);

    // ---------------- Asleep ----------------

    [Fact]
    public void ADragon_SleepsOnItsHoard_AndNeedsNothing()
    {
        var hoard = _sim.Artifacts.HoardOf(_dragon).ToList();
        Assert.NotEmpty(hoard);
        float hunger = _dragon.Needs.Satisfaction(Needs.StandardNeeds.Hunger);
        _sim.RunDays(20);
        Assert.True(_dragon.IsDormant && _dragon.IsSleeping);
        Assert.Equal(_terror.Lair, _dragon.Position);
        Assert.Equal(hunger, _dragon.Needs.Satisfaction(Needs.StandardNeeds.Hunger));
        Assert.Empty(_sim.Lives.Find(_dragon.Name)); // nobody has ever seen it
        Assert.Empty(_events);
    }

    [Fact]
    public void AThief_WhoGetsAway_WakesIt_AndItComesToTheirVillageFirst()
    {
        var village = Villages.Last(s => s.Center.StepsTo(_terror.Lair) <= 50);
        var thief = Grown(village, Leader(village));
        var prize = _sim.Artifacts.HoardOf(_dragon).First();
        thief.Treasure = null;
        for (int i = 0; i < 80; i++) thief.Skills.Practice(Skill.Stealth, 100f, thief.Abilities);
        for (int i = 0; i < 40 && prize.HolderId != thief.Id; i++) if (!_terror.IsAwake) _sim.Dragons.Sneak(thief, prize, _dragon);
        Assert.Equal(thief.Id, prize.HolderId);
        Assert.True(_dragon.IsDormant); // it has not noticed yet

        var woke = RunUntil(DragonChange.Woke, 10);
        Assert.Equal((WakeReason.Theft, thief), (_terror.Reason, woke!.Person));
        var raid = RunUntil(DragonChange.Raided, 12);
        Assert.Equal(village.Id, raid!.Village!.Id);
        Assert.Equal(thief.Id, raid.Raid!.BlamedId);
        Assert.Contains(_sim.Chronicle.Entries, e => e.Text.Contains($"People there blame {thief.Label}"));
        Assert.All(_sim.Creatures.All.Where(c => raid.Raid.Homeless.Contains(c.Id) && c != thief), c => Assert.True(c.Relationships.Opinion(thief.Id) < 20f));
        Assert.Contains(_sim.Chronicle.Entries, e => e.Topic == "Dragon" && e.Text.Contains(prize.Name) && e.Text.Contains(thief.Name));
    }

    // ---------------- Awake ----------------

    [Fact]
    public void ARaid_BurnsHouses_AndIsNews_AndNoChildIsKilled()
    {
        var children = new List<Creature>();
        _sim.Events.Subscribe<CreatureDiedEvent>(e => { if (e.Killer == _dragon && e.Creature.Species.IsSapient && !e.Creature.IsAdult(_sim.Clock)) children.Add(e.Creature); });
        Wake();
        for (int i = 0; i < 3; i++)
        {
            var e = RunUntil(DragonChange.Raided, 40)!;
            Assert.Contains(_sim.Rumours.KnownIn(e.Village!.Id), h => h.Rumour.Kind == RumourKind.Dragon && h.Rumour.DoneBy == _dragon.Id);
            Assert.Contains(_sim.Chronicle.Rumours.HeardIn(e.Village), t => t.Contains(_dragon.Name));
        }
        Assert.True(_terror.Raids.Sum(r => r.HousesBurned) >= 3);
        Assert.Empty(children);
        Assert.Equal(_dragon, Assert.Single(_sim.Lives.Find(_dragon.Name)));
        Assert.Contains(_sim.Lives.Of(_dragon.Id)!.Now, l => l.Contains("burned down"));
    }

    [Fact]
    public void AVillageThatPays_IsLeftAlone_AndTheNextOneHoldsItAgainstThem()
    {
        _sim.Config.Tuning.Dragons.Tribute = 10f;
        foreach (var s in Villages) { _sim.Diplomacy.GiveFood(s, s.Population * 5f); s.StoredFood = s.Population * 5f; }
        Wake();
        _terror.Appetite = 6;
        var paid = RunUntil(DragonChange.Paid, 40)!;
        Assert.Equal(Leader(paid.Village!), paid.Person);
        var next = RunUntil(DragonChange.Raided, 40)!;
        Assert.NotEqual(paid.Village!.Id, next.Village!.Id);
        Assert.True(_sim.Diplomacy.InContact(paid.Village, next.Village));
        Assert.Equal(paid.Village.Id, next.Raid!.PaidById);
        Assert.Contains(_sim.Diplomacy.Ledger.Between(paid.Village.Id, next.Village.Id).GrievancesOf(next.Village.Id), g => g.Reason.Contains(paid.Village.Name + " had paid"));
    }

    [Fact]
    public void WhenItHasHadEnough_ItGoesBackToSleep()
    {
        Wake();
        _terror.Appetite = 1;
        Assert.NotNull(RunUntil(DragonChange.Slept, 60));
        Assert.True(_dragon.IsDormant);
        Assert.Single(_terror.Raids);
        _sim.Config.Tuning.Dragons.WakingChance = 1f;
        _sim.RunDays(28);
        Assert.True(_dragon.IsDormant); // for a long time
    }

    // ---------------- Those who come for it ----------------

    [Fact]
    public void WhoeverLearnsItsWeakSpot_HitsHarder_AndDoesNotRun()
    {
        var hero = Grown(Villages[0]);
        var hunt = _sim.Ambitions.Adopt(hero, AmbitionKind.Slay, AmbitionCause.Home, village: hero.SettlementId, prey: _dragon.Id);
        _sim.Ambitions.DailyUpdate();
        Assert.Equal(PlanStepKind.LearnWeakness, hunt.Step!.Kind); // first things first
        Assert.False(_sim.Dragons.KnowsWeakSpot(hero, _dragon));
        for (int i = 0; i < 60 && hunt.State == AmbitionState.Pursued && hunt.Step?.Kind != PlanStepKind.Hunt; i++)
        {
            while (hunt.Step is { State: PlanStepState.Doing } step && step.Kind != PlanStepKind.Hunt && _sim.Ambitions.Work(hunt, hero)) { }
            _sim.Ambitions.DailyUpdate();
        }
        bool knows = hunt.Count(PlanStepKind.LearnWeakness, PlanStepState.Done) > 0;
        Assert.Equal(PlanStepKind.Hunt, hunt.Step?.Kind);
        Assert.True(knows);
        Assert.NotEmpty(hunt.Supporters);
        Assert.Equal(knows, _sim.Dragons.KnowsWeakSpot(hero, _dragon));
        Assert.All(hunt.Supporters, id => Assert.Equal(knows, _sim.Dragons.KnowsWeakSpot(_sim.Creatures.Get(id)!, _dragon)));
        Assert.True(_sim.Ambitions.StandsFirm(hero, _dragon));
        Assert.False(_sim.Ambitions.StandsFirm(Grown(Villages[1]), _dragon));
        _sim.Combat.Attack(hero, _dragon);
        Assert.Equal((WakeReason.Disturbed, true), (_terror.Reason, _terror.IsAwake));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void WhoeverKillsIt_IsKnownForIt_AndDividesTheGold(bool isKind)
    {
        Wake();
        var first = RunUntil(DragonChange.Raided, 40)!.Village!;
        var home = Villages.First(s => s != first && _sim.Diplomacy.InContact(s, first));
        var hero = Grown(home);
        hero.Epithet = "the Quiet";
        Make(hero, "Altruism", isKind ? 0.9f : 0.1f);
        var stolen = _sim.Artifacts.HoardOf(_dragon).First();
        stolen.ClaimantId = first.Id;
        float trust = _sim.Diplomacy.Ledger.Between(home.Id, first.Id).Trust, grudge = _sim.Diplomacy.Ledger.Between(home.Id, first.Id).Grudge(first.Id);
        _dragon.HitPoints = 0.1f;
        _sim.Combat.DealDamage(hero, _dragon, 50f, "slain by " + hero.Label);

        Assert.False(_dragon.IsAlive);
        Assert.Equal("the Dragonslayer", hero.Epithet);
        Assert.DoesNotContain(_sim.Chronicle.Entries, e => e.Tick == _sim.Clock.Tick && e.Text.Contains("the Quiet"));
        var end = _events.Last();
        Assert.Equal((isKind ? DragonChange.HoardShared : DragonChange.HoardKept, hero), (end.Change, end.Person));
        Assert.Contains(first, end.Others);
        var relation = _sim.Diplomacy.Ledger.Between(home.Id, first.Id);
        if (isKind) Assert.True(relation.Trust > trust); else Assert.True(relation.Grudge(first.Id) > grudge);
        Assert.Equal(isKind, stolen.State == ArtifactState.Enshrined && stolen.KeeperId == first.Id);
        _sim.RunDays(3); // life goes on without it
        Assert.False(_terror.IsAwake);
    }

    // ---------------- Around it ----------------

    [Fact]
    public void ASavedWorld_KeepsItsDragon()
    {
        Wake();
        RunUntil(DragonChange.Raided, 40);
        var file = new MemoryStream();
        WorldSave.Write(_sim, file);
        var again = WorldSave.Read(new MemoryStream(file.ToArray()));
        var terror = Assert.Single(again.Dragons.All);
        Assert.Equal((_terror.Phase, _terror.Lair, _terror.Appetite, _terror.Raids[0].VillageId), (terror.Phase, terror.Lair, terror.Appetite, terror.Raids[0].VillageId));
        _sim.RunDays(12);
        again.RunDays(12);
        Assert.Equal(_terror.Raids.Count, terror.Raids.Count);
        Assert.Equal(_sim.Chronicle.Entries.Last().Text, again.Chronicle.Entries.Last().Text);
    }

    [Theory]
    [InlineData("Hillley", "Hilley")]
    [InlineData("Brookbrook", "Brook")]
    [InlineData("Stonehill", "Stonehill")]
    public void FamilyNames_DoNotStumble(string made, string name) => Assert.Equal(name, WorldNames.Smooth(made));
}
