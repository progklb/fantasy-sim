using System.Text.RegularExpressions;
using FantasySim.Diplomacy;
using FantasySim.Simulation;
using FantasySim.Simulation.Creatures;
using FantasySim.Simulation.Events;
using FantasySim.Simulation.Lore;
using FantasySim.Simulation.Saving;
using FantasySim.Simulation.Social;
using Xunit;
using Xunit.Abstractions;
using Sim = FantasySim.Simulation.Simulation;

namespace FantasySim.Tests;

/// <summary>What wars do to people: it is about those who were really there, and it is remembered.</summary>
public class WarStoryTests
{
    private readonly ITestOutputHelper _output;
    private readonly Sim _sim = Sim.Create(SimulationConfig.Default(3));
    private readonly List<WarMomentEvent> _moments = new();
    private readonly List<string> _chronicle = new();
    private readonly Settlement _ours, _theirs;
    private int _nextBand = 9000;

    public WarStoryTests(ITestOutputHelper output)
    {
        _output = output;
        _sim.RunDays(3);
        _sim.Events.Subscribe<WarMomentEvent>(_moments.Add);
        _sim.Chronicle.EntryAdded += e => _chronicle.Add(e.Text);
        (_ours, _theirs) = Neighbours().First();
    }

    private long Now => _sim.Clock.Tick;
    private int Year => _sim.Clock.TicksPerYear;
    private LooseEnds Ends => _sim.Families.LooseEnds;
    private IEnumerable<string> Stories(string key) => _moments.Where(m => m.Key == key).Select(m => m.Story);

    private IEnumerable<(Settlement, Settlement)> Neighbours()
        => from a in _sim.Settlements.All
           from b in _sim.Settlements.All
           where a.Id != b.Id && _sim.Diplomacy.InContact(a, b) && Fighters(a).Count >= 5 && Fighters(b).Count >= 5
           orderby a.Center.StepsTo(b.Center), a.Id
           select (a, b);

    private List<Creature> Fighters(Settlement s) => _sim.Creatures.All.Where(c => c.SettlementId == s.Id && c.IsAlive && c.IsAdult(_sim.Clock) && c.WarbandId == 0 && c.CaravanId == 0).ToList();

    private War Declare(Settlement a, Settlement b, string cause = "a poisoned well")
    {
        var war = _sim.Diplomacy.Ledger.DeclareWar(a.Id, b.Id, cause, Now);
        _sim.Events.Publish(new WarDeclaredEvent(Now, war, a, b, _sim.Creatures.Get(a.LeaderId) ?? Fighters(a)[0]));
        return war;
    }

    /// <summary>A warband that is already at the gates, without the walk.</summary>
    private Warband March(War war, Settlement from, Settlement to, IReadOnlyList<Creature> members)
    {
        var band = new Warband(_nextBand++, war, from.Id, members[0].Id, Now) { StartingSize = members.Count, Resisted = true };
        foreach (var c in members) { band.MemberIds.Add(c.Id); c.WarbandId = band.Id; }
        _sim.Events.Publish(new WarbandMarchedEvent(Now, band, from, to, members[0]));
        return band;
    }

    private IEnumerable<Creature> In(Warband band) => band.Members.Select(id => _sim.Creatures.Get(id)).Where(c => c is { IsAlive: true }).Select(c => c!);

    private void Begin(Warband band, Settlement from, Settlement to)
        => _sim.Events.Publish(new BattleBeganEvent(Now, band, from, to, In(band).ToList(), Fighters(to)));

    private void End(Warband band, Settlement from, Settlement to, bool won) => _sim.Events.Publish(new BattleEvent(Now, band, from, to, won));

    private void ComeHome(Warband band, Settlement home)
    {
        _sim.Events.Publish(new WarbandHomeEvent(Now, band, home));
        foreach (var c in _sim.Creatures.All) if (c.WarbandId == band.Id) c.WarbandId = 0;
    }

    [Fact]
    public void ABattle_IsToldByName()
    {
        var band = March(Declare(_ours, _theirs), _ours, _theirs, Fighters(_ours).Take(5).ToList());
        Begin(band, _ours, _theirs);
        var captain = _sim.Creatures.Get(band.CaptainId)!;
        var killer = Fighters(_theirs)[0];
        _sim.Kill(captain, "slain by " + killer.Label, killer);
        End(band, _ours, _theirs, won: false);

        string battle = Assert.Single(Stories("battle"));
        Assert.StartsWith(captain.Label + " and four others from " + _ours.Name, battle);
        Assert.Contains(killer.Label + " killed " + captain.Name, battle);
        Assert.EndsWith($"{captain.Label} of {_ours.Name} was the only one who died", battle);
        Assert.Contains(battle + ".", _chronicle);
    }

    [Fact]
    public void TheDead_BelongToTheBattleTheyFellIn()
    {
        var (third, _) = Neighbours().First(p => p.Item1 != _ours && p.Item1 != _theirs && p.Item2 == _theirs);
        var bands = new[] { _ours, third }.Select(s => (Village: s, Band: March(Declare(s, _theirs), s, _theirs, Fighters(s).Take(4).ToList()))).ToList();
        foreach (var (village, band) in bands) Begin(band, village, _theirs);
        var (victim, killer) = (Fighters(_theirs).Last(), In(bands[0].Band).Last());
        _sim.Kill(victim, "slain by " + killer.Label, killer);
        Assert.Contains(victim.Id, _sim.Wars.Battles.Single(b => b.BandId == bands[0].Band.Id).Fallen);
        Assert.DoesNotContain(victim.Id, _sim.Wars.Battles.Single(b => b.BandId == bands[1].Band.Id).Fallen);
    }

    [Fact]
    public void WhoKilledHowMany_CountsEveryBattleAtThatVillage()
    {
        var (third, _) = Neighbours().First(p => p.Item1 != _ours && p.Item1 != _theirs && p.Item2 == _theirs);
        var bands = new[] { _ours, third }.Select(s => (Village: s, Band: March(Declare(s, _theirs), s, _theirs, Fighters(s).Take(4).ToList()))).ToList();
        foreach (var (village, band) in bands) Begin(band, village, _theirs);
        var defenders = Fighters(_theirs);
        foreach (var (killer, band) in new[] { (defenders[0], bands[0].Band), (defenders[1], bands[1].Band) }) // the last battle was somebody else's
            _sim.Kill(In(band).Last(), "slain by " + killer.Label, killer);
        foreach (var (village, band) in bands) End(band, village, _theirs, won: false);
        foreach (var b in _sim.Wars.Battles) b.EndedTick = Now - Year;

        var child = _sim.Creatures.All.First(c => c.Species.IsSapient && !c.IsInfant(_sim.Clock) && c.AgeYears(_sim.Clock) < 13f);
        child.SettlementId = _theirs.Id;
        child.Position = defenders[0].Position;
        _sim.Step(); // so that the world notices where the child is now
        Assert.True(_sim.Wars.Force(defenders[0], "a child asked"));
        Assert.DoesNotContain("It was none", Assert.Single(Stories("a child asked")));
    }

    [Fact]
    public void ADeathNotice_SaysWhereTheyLived_NotThatTheyDiedThere()
    {
        var (victim, killer) = (Fighters(_ours)[0], Fighters(_theirs)[0]);
        victim.Position = _theirs.Center;
        _sim.Kill(victim, "slain by " + killer.Label, killer);
        string notice = Assert.Single(_chronicle, t => t.StartsWith($"{victim.Label} of {_ours.Name}, "));
        Assert.Contains($", aged {(int)victim.AgeYears(_sim.Clock)}, was slain by {killer.Label}", notice);
        Assert.DoesNotContain(" in " + _ours.Name, notice);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void WhateverWasLeftOpenAtTheGate_IsSettledWhenTheyComeHome(bool falls)
    {
        var members = Fighters(_ours).Take(3).ToList();
        var (captain, soldier) = (members[0], members[1]);
        var (partner, parent) = (Fighters(_ours)[3], Fighters(_ours)[4]);
        var band = March(Declare(_ours, _theirs), _ours, _theirs, members);
        Ends.RemoveAll(l => l.Other == soldier.Id);
        Ends.Add(LooseEndKind.Begged, partner, soldier, null, Now).Thing = "boots";
        Ends.Add(LooseEndKind.BringHome, captain, soldier, parent, Now);
        Begin(band, _ours, _theirs);
        Ends.RemoveAll(l => l.Kind == LooseEndKind.Coward);
        if (falls) _sim.Kill(soldier, "slain by " + Fighters(_theirs)[0].Label, Fighters(_theirs)[0]);
        End(band, _ours, _theirs, won: false);
        Assert.NotNull(Ends.Find(LooseEndKind.Begged, partner)); // nobody at home knows yet
        ComeHome(band, _ours);

        Assert.Contains(Stories("begged answered"), s => s.Contains(soldier.Label) && s.Contains(partner.Name) && s.Contains("boots"));
        Assert.Contains(Stories(falls ? "broken promise" : "kept promise"), s => s.Contains(captain.Label) && s.Contains(parent.Label));
        Assert.Equal(falls, Ends.Find(LooseEndKind.Blames, parent, captain) != null);
        Assert.DoesNotContain(Ends.All, l => l.Other == soldier.Id && l.Kind is LooseEndKind.Begged or LooseEndKind.BringHome);
    }

    [Fact]
    public void ThoseWhoSparedEachOther_DoNotFight()
    {
        var war = Declare(_ours, _theirs);
        var (a, b) = (Fighters(_ours)[0], Fighters(_theirs)[0]);
        Assert.False(_sim.Wars.WillNotFight(a, b));
        Ends.Add(LooseEndKind.LifeDebt, b, a, null, Now);
        Assert.True(_sim.Wars.WillNotFight(a, b));
        Assert.True(_sim.Wars.WillNotFight(b, a));
        Assert.False(war.IsOver);
    }

    [Fact]
    public void YearsLater_PeopleComeBackToIt()
    {
        var (c, neighbour) = (Fighters(_ours)[0], Fighters(_ours).Skip(1).First(o => o.Personality.Altruism > 0.5f));
        foreach (var o in Fighters(_ours)) o.Position = c.Position;
        long before = Now - 2 * Year;

        Ends.Add(LooseEndKind.Coward, c, neighbour, null, before);
        float opinion = neighbour.Relationships.Opinion(c.Id);
        Assert.True(_sim.Wars.Force(c, "the empty seat"));
        Assert.Null(Ends.Find(LooseEndKind.Coward, c));
        Assert.Contains(Stories("the empty seat"), s => s.Contains(c.Label));

        var enemy = Fighters(_theirs)[0];
        Ends.Add(LooseEndKind.Scar, c, enemy, null, before);
        Ends.Add(LooseEndKind.Scar, enemy, c, null, before);
        Assert.True(_sim.Wars.Force(c, "scars"));
        Assert.Contains(Stories("scars"), s => s.Contains(c.Label) && s.Contains(enemy.Label));
        Assert.True(c.Relationships.Opinion(enemy.Id) > 0f);
        Assert.False(_sim.Wars.Force(enemy, "scars")); // it is settled for both of them

        Ends.Add(LooseEndKind.Traitor, c, neighbour, null, before, isKnown: false);
        Assert.Contains("Saw the enemy coming, and has told nobody", _sim.TakeSnapshot().Creatures.First(s => s.Id == c.Id.Value).Unfinished);
        Assert.True(_sim.Wars.Force(c, "came out"));
        Assert.True(neighbour.Relationships.Opinion(c.Id) < opinion);
    }

    [Fact]
    public void SomeoneWhoHasLostTooMuch_CanEndAWar()
    {
        var mourner = Fighters(_ours).First(c => c.Personality.Altruism >= 0.5f && _sim.LivingKin(c).Any());
        var war = Declare(_ours, _theirs);
        var killer = Fighters(_theirs)[0];
        _sim.Kill(_sim.LivingKin(mourner)[0], "slain by " + killer.Label, killer);
        Assert.True(_sim.Wars.Force(mourner, "enough"));
        Assert.True(war.IsOver);
        Assert.NotEmpty(Stories("peace"));
    }

    [Fact]
    public void AWorldAtWar_CarriesOnTheSameAfterLoading()
    {
        for (int i = 0; i < 150 && !_sim.Wars.Battles.Any(b => !b.IsOver); i++)
        {
            if (!_sim.Diplomacy.Ledger.Wars.Any()) Declare(_ours, _theirs);
            for (int hour = 0; hour < 24 && !_sim.Wars.Battles.Any(b => !b.IsOver); hour++) _sim.Step();
        }
        Assert.Contains(_sim.Wars.Battles, b => !b.IsOver); // saved in the middle of the fighting
        var file = new MemoryStream();
        WorldSave.Write(_sim, file);
        var loaded = WorldSave.Read(new MemoryStream(file.ToArray()));
        _sim.RunDays(15);
        loaded.RunDays(15);
        Assert.Equal(_sim.Chronicle.Entries.Select(e => e.ToString()), loaded.Chronicle.Entries.Select(e => e.ToString()));
        Assert.Contains(_moments, m => m.Key == "battle");
    }

    /// <summary>Fights a great many small wars with everything that can go wrong in them, and reads what the chronicle says about it.</summary>
    [Fact]
    public void EveryStory_ReadsWell_AndBreaksNothing()
    {
        for (int round = 0; round < 40; round++)
        {
            var pairs = Neighbours().ToList();
            if (pairs.Count == 0) break;
            var (a, b) = pairs[round % pairs.Count];
            LeaveThingsUnfinished(round, a, b);
            var war = Declare(a, b);
            var band = March(war, a, b, Fighters(a).Take(7).ToList());
            foreach (var c in In(band)) c.Position = b.Center;
            Begin(band, a, b);
            _sim.Step();
            Fight(round, band, b);
            End(band, a, b, won: round % 2 == 0);
            ComeHome(band, a);
            if (round % 3 == 0) foreach (var c in Fighters(a)) _sim.Wars.Force(c, "enough");
            if (!war.IsOver) _sim.Diplomacy.TalkIntoPeace(war);
            foreach (var c in Fighters(a).Concat(Fighters(b)))
                foreach (var key in _sim.Wars.Possible(c).Distinct())
                    if (c.IsAlive && _moments.Count(m => m.Key == key) < 12) _sim.Wars.Force(c, key);
            _sim.RunDays(3);
        }
        foreach (var g in _moments.GroupBy(m => m.Key).OrderBy(g => g.Key))
        {
            _output.WriteLine($"{g.Key} ({g.Count()})");
            foreach (var story in g.Select(m => m.Story).Reverse().Take(4)) _output.WriteLine("    " + story);
        }
        foreach (var m in _moments)
        {
            Assert.Matches(new Regex("^[A-Z\"].*[^ .,]$"), m.Story);
            Assert.DoesNotContain("  ", m.Story);
            Assert.DoesNotContain("..", m.Story);
            Assert.DoesNotContain(" ,", m.Story);
            Assert.DoesNotContain(",,", m.Story);
        }
        int kinds = _moments.Select(m => m.Key).Distinct().Count();
        Assert.True(kinds >= 40, $"only {kinds} different moments were told");
    }

    private void Fight(int round, Warband band, Settlement target)
    {
        var raiders = In(band).ToList(); var defenders = Fighters(target);
        void Hit(Creature by, Creature who, bool kill)
        {
            who.LastAttackerId = by.Id;
            who.LastAttackedTick = Now;
            if (!kill) { who.HitPoints = who.MaxHitPoints * 0.35f; return; }
            by.Kills++;
            _sim.Kill(who, "slain by " + by.Label, by);
        }
        if (raiders.Count < 3 || defenders.Count < 3) return;
        Hit(defenders[1], raiders[1], kill: false);
        Hit(raiders[1], defenders[1], kill: false);
        if (round % 4 == 1) Hit(defenders[0], raiders[0], kill: true);
        if (round % 2 == 1) Hit(raiders[2], defenders[2], kill: true); // not too often, or the villages run out of people
        if (round % 4 == 3) Hit(defenders[0], raiders[2], kill: true);
        if (round % 5 == 0) band.BurnedOutId = defenders[0].Id;
        band.Loot = 12f;
    }

    /// <summary>Gives people on both sides something from years ago that a war can bring to an end.</summary>
    private void LeaveThingsUnfinished(int round, Settlement a, Settlement b)
    {
        long before = Now - 2 * Year;
        var (ours, theirs) = (Fighters(a), Fighters(b));
        int i = round % 3;
        Creature Pick(List<Creature> from, int n) => from[(i + n) % from.Count];
        void Leave(LooseEndKind kind, Creature who, Creature other, Creature? about = null, bool isKnown = true) { if (who != other) Ends.Add(kind, who, other, about, before, isKnown); }
        switch (round % 6)
        {
            case 0: Leave(LooseEndKind.Boasted, Pick(ours, 1), Pick(ours, 0)); Leave(LooseEndKind.Coward, Pick(ours, 2), Pick(ours, 0)); break;
            case 1: Leave(LooseEndKind.LifeDebt, Pick(ours, 1), Pick(theirs, 1)); Leave(LooseEndKind.Comrades, Pick(ours, 2), Pick(ours, 3)); break;
            case 2: Leave(LooseEndKind.Widows, Pick(ours, 1), Pick(theirs, 1)); Leave(LooseEndKind.Unsaid, Pick(ours, 6), Pick(ours, 1)); break;
            case 3: Leave(LooseEndKind.Wager, Pick(ours, 1), Pick(ours, 2)); Leave(LooseEndKind.Traitor, Pick(ours, 4), Pick(ours, 0), isKnown: false); break;
            case 4: if (_sim.Dead.LastOrDefault(d => d.Species.IsSapient) is Creature dead) { Leave(LooseEndKind.Lie, Pick(ours, 1), Pick(ours, 4), dead, false); Leave(LooseEndKind.Blames, Pick(ours, 3), Pick(ours, 0), dead); Leave(LooseEndKind.Vow, Pick(ours, 1), Pick(theirs, 0), dead); } break;
            default: Leave(LooseEndKind.Betrothed, Pick(ours, 5), Pick(ours, 1)); Pick(theirs, 2).Relationships.Adjust(b.LeaderId, -100f, Now); break;
        }
        foreach (var (x, y) in new[] { (Pick(ours, 3), Pick(theirs, 3)), (Pick(theirs, 3), Pick(ours, 3)) }) x.Relationships.Adjust(y.Id, 40f, Now);
    }
}
