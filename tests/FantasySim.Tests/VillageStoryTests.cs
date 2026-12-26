using System.Reflection;
using System.Text.RegularExpressions;
using FantasySim.Beliefs;
using FantasySim.Diplomacy;
using FantasySim.Economy;
using FantasySim.Needs;
using FantasySim.Simulation;
using FantasySim.Simulation.Creatures;
using FantasySim.Simulation.Events;
using FantasySim.Simulation.Lore;
using FantasySim.Simulation.Saving;
using FantasySim.Simulation.Social;
using FantasySim.Simulation.Trade;
using FantasySim.World.Structures;
using Xunit;
using Xunit.Abstractions;
using Bargain = FantasySim.Economy.Bargain;
using Sim = FantasySim.Simulation.Simulation;

namespace FantasySim.Tests;

/// <summary>What is told about a village has to be so: a player may want to make use of it.</summary>
public class VillageStoryTests
{
    private readonly ITestOutputHelper _output;
    private Sim _sim = Sim.Create(SimulationConfig.Default(3));
    private readonly List<VillageMomentEvent> _moments = new();
    private readonly List<string> _chronicle = new();
    private Settlement _village;

    public VillageStoryTests(ITestOutputHelper output)
    {
        _output = output;
        _sim.RunDays(3);
        _sim.Events.Subscribe<VillageMomentEvent>(_moments.Add);
        _village = _sim.Settlements.All.OrderByDescending(s => Adults(s).Count).First();
    }

    private long Now => _sim.Clock.Tick;
    private int Year => _sim.Clock.TicksPerYear;
    private LooseEnds Ends => _sim.Families.LooseEnds;
    private string Story(string key) => _moments.Last(m => m.Key == key).Story;
    private List<Creature> Adults(Settlement s) => _sim.Creatures.All.Where(c => c.SettlementId == s.Id && c.IsAlive && c.IsAdult(_sim.Clock) && c.WarbandId == 0 && c.CaravanId == 0).ToList();

    /// <summary>People who are nothing to each other, so that no older story gets in the way.</summary>
    private (Creature, Creature) Strangers(Func<Creature, bool>? second = null)
        => (from a in Adults(_village) from b in Adults(_village) where a != b && !Disposition.IsKin(a, b) && a.HomeId != b.HomeId && !a.HomeId.IsNone && !b.HomeId.IsNone && second?.Invoke(b) != false select (a, b)).First();

    private static void Make(Creature c, string trait, float value)
        => typeof(Personality).GetField($"<{trait}>k__BackingField", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(c.Personality, value);

    private Creature Elect(Creature c)
    {
        foreach (var o in Adults(_village)) o.Renown = 0f;
        c.Renown = 500f;
        _sim.Settlements.ElectLeader(_village);
        Assert.Equal(c.Id, _village.LeaderId);
        return c;
    }

    /// <summary>One leads, and then the other takes their place.</summary>
    private (Creature Old, Creature New) Replace(float altruism = 0.1f)
    {
        var (old, now) = Strangers();
        Make(old, "Altruism", altruism);
        Make(old, "Aggression", 1f - altruism);
        Elect(old);
        _sim.RunDays(1);
        Elect(now);
        return (old, now);
    }

    private void Feast(string rite, params Creature[] guests)
    {
        var gathering = new Gathering(Custom.Rite(rite), Now, Now + 6);
        foreach (var g in guests) gathering.Attendees.Add(g.Id);
        _sim.Events.Publish(new RiteHeldEvent(Now, _village, gathering));
    }

    private void Fill(Creature c, float meals)
    {
        if (_sim.World.Structures.Get(c.HomeId) is not Structure home) return;
        home.WithdrawFood(1000f);
        home.DepositFood(meals);
    }

    private void Starve(Creature c)
    {
        Fill(c, 0f);
        c.Inventory.TakeFood(1000f);
        c.Needs.TryGet(StandardNeeds.Hunger)!.Satisfy(-0.9f);
    }

    private (Settlement, Settlement) Two() { var all = _sim.Settlements.All.OrderByDescending(s => s.Population).ToList(); return (all[0], all[1]); }

    private void Bring(Settlement from, Settlement to, Creature master)
    {
        var caravan = new Caravan(9000, from.Id, to.Id, Bargain.Gift(new[] { new Lot(StandardGoods.Food, 5f, 1f) }), true, new TradeRoute(from.Id, to.Id), master.Id, Now);
        _sim.Events.Publish(new CaravanTradedEvent(Now, caravan, from, to, master, caravan.Plan.Exports, new List<Lot>(), false, false));
    }

    // ---------------- Leaders ----------------

    [Fact]
    public void AProudLeader_WhoIsReplaced_ReallyResentsIt()
    {
        var (old, now) = Replace();

        Assert.Contains($"{old.Label}", Story("chosen"));
        Assert.Matches($"has not forgiven {now.Name}|was so angry about losing|not a fair choice|is angry with {now.Name}|is angry about losing", Story("chosen"));
        Assert.True(old.Relationships.Opinion(now.Id) < -20f);
        var end = Ends.Find(LooseEndKind.Ousted, old, now)!;
        Assert.Equal(_village.Name, end.Thing);
        Assert.Single(_sim.Chronicle.Entries.Where(e => e.Tick == Now && e.Text.Contains("leader") && e.Text.Contains(_village.Name)));
        Assert.Contains(_sim.Chronicle.Entries, e => e.Text == Story("chosen") + ".");
    }

    [Fact]
    public void AKindLeader_WhoIsReplaced_IsGladToHandOver()
    {
        var (old, now) = Replace(altruism: 0.9f);

        Assert.Contains("was the first to congratulate them", Story("chosen"));
        Assert.True(old.Relationships.Opinion(now.Id) > 0f);
        Assert.Null(Ends.Find(LooseEndKind.Ousted, old));
    }

    [Fact]
    public void TheReasonGiven_IsTheOneThatDecidedIt()
    {
        var (a, b) = Strangers();
        foreach (var o in Adults(_village)) o.Renown = 0f;
        a.Renown = 40f;
        b.Renown = 30f;

        var (best, other) = (_sim.Settlements.StandingOf(_village, a), _sim.Settlements.StandingOf(_village, b));
        Assert.Equal(40f, best.Renown);
        Assert.Equal(best.Renown + best.Experience + best.Charm + best.Age + best.Custom + best.Treasure - best.Newcomer, best.Total, 0.01f);
        var standings = _sim.Settlements.Standings(_village);
        Assert.Equal(standings.OrderByDescending(s => s.Total).Select(s => s.Who), standings.Select(s => s.Who));
        if (best.Renown - other.Renown > best.Experience - other.Experience && best.Renown - other.Renown > best.Charm - other.Charm) Assert.Equal(StandingReason.Renown, best.ReasonOver(other));
    }

    [Fact]
    public void WhoeverWasReplaced_CanTalkTheLeaderDown_AndTakeThePlaceBack()
    {
        var (old, now) = Replace();
        _sim.RunDays(4);
        now.Renown = 20f;
        var neighbour = Adults(_village).First(c => c != old && c != now && !Disposition.IsKin(c, now));
        float before = neighbour.Relationships.Opinion(now.Id);

        Assert.True(_sim.Villages.Force(old, "undermined"));
        Assert.Equal(14f, now.Renown, 0.01f);
        Assert.True(neighbour.Relationships.Opinion(now.Id) < before);

        Elect(old);
        Assert.Contains($"{old.Label} leads {_village.Name} again", Story("chosen"));
        Assert.Null(Ends.Find(LooseEndKind.Ousted, old));
    }

    [Fact]
    public void WhoeverWasReplaced_StaysAwayFromTheFeast_BecauseOfTheLeader()
    {
        var (old, now) = Replace();
        Assert.True(_sim.Villages.StaysAway(old, _village));
        Assert.False(_sim.Villages.StaysAway(now, _village));

        old.Position = _village.Center;
        Tell("stayed away", () => Feast(Rites.HarvestFeast, now, Adults(_village).First(c => c != old && c != now)));
        Assert.StartsWith($"{old.Label} did not come to the harvest feast in {_village.Name}, because {now.Label}", Story("stayed away"));
    }

    // ---------------- Hunger ----------------

    [Fact]
    public void AVillage_RemembersWhoFedIt_AndWhoRefused()
    {
        var (a, b) = Two();
        Assert.Equal(0f, _sim.Villages.Owes(b, a));

        Bring(a, b, Adults(a)[0]);
        Assert.True(_sim.Villages.Owes(b, a) > 0f);
        Assert.Contains($"brought food from {a.Name} to {b.Name}", Story("food brought"));

        _sim.Diplomacy.OnGrainWithheld(b, a);
        Assert.True(_sim.Villages.Owes(b, a) < 0f);
        Assert.True(_sim.Villages.FoodMemories.Single(f => f.HungryId == b.Id && f.OtherId == a.Id).WasRefused);

        string answer = _sim.Villages.Refuse(a, b); // now it is the other way round
        Assert.Contains("reminded them that they had refused", answer);
        Assert.Equal(0f, _sim.Villages.Owes(b, a)); // now they are even
    }

    [Fact]
    public void FeedingThoseWhoRefused_EndsTheGrudge()
    {
        var (a, b) = Two();
        _sim.Villages.Refuse(b, a);
        Bring(b, a, Adults(b)[0]);

        Assert.Contains($"although {a.Name} had refused to feed them", Story("food brought"));
        Assert.Equal(0f, _sim.Villages.Owes(b, a));
    }

    [Fact]
    public void FoodThatKeepsComing_IsCounted()
    {
        var (a, b) = Two();
        var master = Adults(a)[0];
        for (int i = 0; i < 5; i++) { Bring(a, b, master); _sim.Step(); }

        Assert.Contains("for the fifth time", Story("food brought"));
        Assert.Equal(5, _sim.Villages.FoodMemories.Single(f => f.HungryId == b.Id && f.OtherId == a.Id).TimesFed);
        Assert.Single(_sim.Chronicle.Entries.Where(e => e.Text.Contains(master.Name) && e.Text.Contains("for the fifth time")));
    }

    [Fact]
    public void GoingToWarAgainstThoseWhoFedYou_IsHeldAgainstTheLeader()
    {
        var (a, b) = Two();
        var (leader, critic) = (Adults(a)[0], Adults(a).First(c => !Disposition.IsKin(c, Adults(a)[0]) && c != Adults(a)[0]));
        foreach (var c in Adults(a)) Make(c, "Altruism", c == critic ? 0.95f : 0.3f);
        Bring(b, a, Adults(b)[0]);
        float before = critic.Relationships.Opinion(leader.Id);
        var war = _sim.Diplomacy.Ledger.DeclareWar(a.Id, b.Id, "a poisoned well", Now);
        _sim.Events.Publish(new WarDeclaredEvent(Now, war, a, b, leader));

        Assert.StartsWith($"{critic.Label} was against it", Story("bit the hand"));
        Assert.True(critic.Relationships.Opinion(leader.Id) < before);
    }

    [Fact]
    public void SharedFood_ReallyMoves_AndIsPaidBack()
    {
        var (giver, poor) = Strangers();
        poor.Position = giver.Position;
        Make(giver, "Altruism", 0.9f);
        foreach (var c in Adults(_village)) c.Needs.TryGet(StandardNeeds.Hunger)!.Satisfy(1f);
        Starve(poor);
        Fill(giver, 6f);
        _village.LeaderId = poor.Id;

        Assert.True(_sim.Villages.Force(giver, "shared"));
        Assert.True(_sim.World.Structures.Get(giver.HomeId)!.StoredFood <= 3.01f);
        var debt = Ends.All.Single(l => l.Kind == LooseEndKind.FedBy && l.Other == giver.Id);
        var fed = _sim.Creatures.Get(debt.Who)!;
        Assert.Contains(fed.Label, Story("shared"));

        Starve(giver);
        Fill(fed, 6f);
        fed.Position = giver.Position;
        Assert.True(_sim.Villages.Force(fed, "fed in turn"));
        Assert.DoesNotContain(debt, Ends.All);
    }

    [Fact]
    public void WhoeverIsTurnedAway_DoesNotForgetIt()
    {
        var (mean, poor) = Strangers();
        poor.Position = mean.Position;
        Make(mean, "Altruism", 0.1f);
        foreach (var c in Adults(_village).Where(c => c.HomeId != mean.HomeId)) Starve(c);
        Fill(mean, 6f);
        _village.LeaderId = poor.Id;

        Assert.True(_sim.Villages.Force(mean, "turned away"));
        var grudge = Ends.All.Single(l => l.Kind == LooseEndKind.TurnedAway && l.Other == mean.Id);
        Assert.True(_sim.Creatures.Get(grudge.Who)!.Relationships.Opinion(mean.Id) < -20f);
        Assert.StartsWith("Was turned away by " + mean.Label, LooseEnds.Describe(_sim, grudge, _sim.Creatures.Get(grudge.Who)!));
    }

    // ---------------- Feasts and buildings ----------------

    [Fact]
    public void TheTrialOfYouth_HasAWinner_WhoIsRemembered()
    {
        var guests = Adults(_village).Where(c => !c.IsElder(_sim.Clock)).OrderBy(c => c.CombatPower).Take(4).ToArray(); // so that anyone could win
        float before = guests.Sum(c => c.Renown);
        Feast(Rites.Trial, guests);
        Assert.Equal(before + 3f, guests.Sum(c => c.Renown), 0.01f);
        for (int i = 0; i < 10 && !_moments.Any(m => m.Key == "trial" && m.Story.Contains("the last time")); i++) Feast(Rites.Trial, guests);
        Assert.Contains(_moments, m => m.Key == "trial" && m.Story.Contains("who had won it the last time"));
    }

    [Fact]
    public void AFeast_IsOnlyCalledTheFirst_Once()
    {
        for (int i = 0; i < 2; i++)
        {
            var gathering = new Gathering(Custom.Rite(Rites.SpringDance), Now, Now + 6) { IsFirst = i == 0 };
            _sim.Events.Publish(new RiteHeldEvent(Now, _village, gathering));
            _sim.Step();
        }
        Assert.Single(_sim.Chronicle.Entries.Where(e => e.Text.StartsWith($"{_village.Name} held its first spring dance")));
    }

    [Fact]
    public void TheKiller_WhoComesToTheDayOfTheDead_IsForgivenOrSentHome()
    {
        // Nobody else whom they would mourn first.
        var (killer, mourner) = Strangers(c => !_sim.LostKin(c).Any());
        var dead = Adults(_village).FirstOrDefault(c => c.Id == mourner.PartnerId) ?? Adults(_village).First(c => c != killer && c != mourner && !Disposition.IsKin(c, killer));
        mourner.PartnerId = dead.Id;
        dead.PartnerId = mourner.Id;
        mourner.Relationships.GetOrCreate(dead.Id).Bond = dead.Relationships.GetOrCreate(mourner.Id).Bond = Bond.Partner;
        _sim.Kill(dead, "slain by " + killer.Label, killer);
        Make(mourner, "Altruism", 0.9f);
        Tell("killer forgiven", () => Feast(Rites.DayOfTheDead, killer, mourner));

        Assert.StartsWith($"{killer.Label}, who had killed {dead.Label}, came to the day of the dead", Story("killer forgiven"));
        Assert.True(mourner.Relationships.Opinion(killer.Id) >= 0f);
    }

    [Fact]
    public void AFirstBuilding_IsToldOnce()
    {
        var builder = Adults(_village)[0];
        for (int i = 0; i < 2; i++)
        {
            var s = _sim.World.Structures.All.First(x => x.IsComplete && x.Kind == StructureKind.Hut);
            var market = new Structure(new FantasySim.Core.EntityId(900000 + i), StructureKind.Market, s.Position, builder.Id, Now);
            _sim.Events.Publish(new StructureBuiltEvent(Now, market, builder));
            _sim.Step();
        }
        Assert.True(_moments.Count(m => m.Key == "first building") <= 1);
    }

    // ---------------- All of it ----------------

    [Fact]
    public void WhatVillagesRemember_IsSaved()
    {
        var (old, now) = Replace();
        var (a, b) = Two();
        _sim.Villages.Refuse(b, a);
        using var file = new MemoryStream();
        WorldSave.Write(_sim, file);
        file.Position = 0;
        var loaded = WorldSave.Read(file);

        Assert.Equal(_sim.Villages.Owes(b, a), loaded.Villages.Owes(loaded.Settlements.Get(b.Id)!, loaded.Settlements.Get(a.Id)!));
        Assert.NotNull(loaded.Families.LooseEnds.All.SingleOrDefault(l => l.Kind == LooseEndKind.Ousted && l.Who == old.Id && l.Other == now.Id));
    }

    [Fact]
    public void EveryStory_ReadsWell()
    {
        foreach (int seed in new[] { 3, 7 })
        {
            _sim = Sim.Create(SimulationConfig.Default(seed));
            _sim.Events.Subscribe<VillageMomentEvent>(_moments.Add);
            for (int day = 0; day < 28 * 2; day++)
            {
                _sim.RunDays(1);
                if (day % 4 == 3) foreach (var s in _sim.Settlements.All.ToList()) HoldAFeast(s, day / 4);
                foreach (var c in _sim.Creatures.All.Where(c => c.IsAlive && c.Species.IsSapient).ToList())
                    foreach (var key in _sim.Villages.Possible(c).Distinct().ToList())
                        if (c.IsAlive && _moments.Count(m => m.Key == key) < 10) _sim.Villages.Force(c, key);
            }
        }
        foreach (var g in _moments.GroupBy(m => m.Key).OrderBy(g => g.Key))
        {
            _output.WriteLine($"{g.Key} ({g.Count()})");
            foreach (var story in g.Select(m => m.Story).Reverse().Take(4)) _output.WriteLine("    " + story);
        }
        foreach (var m in _moments)
        {
            Assert.Matches(new Regex("^[A-Z\"].*[^ .,]$"), m.Story);
            foreach (var bad in new[] { "  ", "..", " ,", ",,", "[", "]" }) Assert.DoesNotContain(bad, m.Story);
        }
        int kinds = _moments.Select(m => m.Key).Distinct().Count();
        Assert.True(kinds >= 18, $"only {kinds} different moments were told");
    }

    /// <summary>More feasts than anyone would hold, among people with more to say to each other than usual.</summary>
    private void HoldAFeast(Settlement village, int round)
    {
        _village = village;
        var people = Adults(village);
        if (people.Count < 5) return;
        var (killer, dead) = (people[round % people.Count], people[(round + 2) % people.Count]);
        if (round % 5 == 3 && people.Count > 7 && !Disposition.IsKin(killer, dead)) _sim.Kill(dead, "slain by " + killer.Label, killer);
        foreach (var c in people) if (!c.HomeId.IsNone && round % 3 == 0) Fill(c, 0.1f);
        for (int i = 1; i < people.Count; i++) foreach (var (x, y) in new[] { (people[i], people[i - 1]), (people[i - 1], people[i]) }) x.Relationships.Adjust(y.Id, round % 2 == 0 ? -80f : 60f, Now);
        foreach (var c in people) c.Position = village.Center;
        var guests = people.Where(c => c.IsAlive && !_sim.Villages.StaysAway(c, village) && (c != killer || round % 2 == 0)).ToArray();
        foreach (var rite in new[] { Rites.HarvestFeast, Rites.MidwinterVigil, Rites.SpringDance, Rites.DayOfTheDead, Rites.Trial }) Feast(rite, guests);
    }

    /// <summary>Which of several stories is told is up to chance, so try until it is this one.</summary>
    private void Tell(string key, Action happen)
    {
        for (int i = 0; i < 60 && _moments.All(m => m.Key != key); i++) happen();
    }
}
