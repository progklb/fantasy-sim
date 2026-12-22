using FantasySim.Diplomacy;
using FantasySim.Simulation;
using FantasySim.Simulation.Events;
using FantasySim.Simulation.Social;
using Xunit;
using Sim = FantasySim.Simulation.Simulation;

namespace FantasySim.Tests;

public class DiplomacyTests
{
    private static readonly Ruler Warlord = new(0.9f, 0.8f, 0.2f);
    private static readonly Ruler Peacemaker = new(0.1f, 0.4f, 0.9f);

    [Fact]
    public void Grudges_AddUp_RememberTheWorst_AndFade()
    {
        var r = new Relation(1, 2);
        r.Wrong(1, "a stolen goat", 5f, 0);
        r.Wrong(1, "the killing of Bram", 25f, 10);
        Assert.True(r.Grudge(1) >= 30f);
        Assert.Equal(0f, r.Grudge(2));
        Assert.Equal("the killing of Bram", r.WorstOf(1)!.Reason);
        float before = r.Grudge(1);
        r.Forgive(0.5f);
        Assert.True(r.Grudge(1) < before);
    }

    [Fact]
    public void AttackingAnAlly_IsABetrayal()
    {
        var ledger = new DiplomaticLedger();
        ledger.Ally(1, 2, 0);
        Assert.Contains(2, ledger.AlliesOf(1));
        var war = ledger.DeclareWar(1, 2, "full granaries", 5);
        Assert.True(war.WasBetrayal);
        Assert.True(ledger.AtWar(2, 1));
        Assert.Empty(ledger.AlliesOf(1));
        Assert.False(ledger.DeclareWar(1, 3, "a quarrel", 6).WasBetrayal);
    }

    [Fact]
    public void DecisivePeace_MakesTheLoserPay()
    {
        var ledger = new DiplomaticLedger();
        var war = ledger.DeclareWar(1, 2, "a quarrel", 0);
        ledger.MakePeace(war, WarOutcome.AttackerVictory, true, 100, 500);
        Assert.True(war.IsOver);
        Assert.Empty(ledger.Wars);
        Assert.Equal(1, ledger.OverlordOf(2));
        Assert.Equal(0, ledger.OverlordOf(1));
    }

    [Fact]
    public void Truces_RunOut()
    {
        var ledger = new DiplomaticLedger();
        ledger.MakePeace(ledger.DeclareWar(1, 2, "a quarrel", 0), WarOutcome.Stalemate, false, 100, 500);
        ledger.Age(400, 0f);
        Assert.Equal(Pact.Truce, ledger.PactBetween(1, 2));
        ledger.Age(501, 0f);
        Assert.Equal(Pact.None, ledger.PactBetween(1, 2));
    }

    [Fact]
    public void Rulers_SeeTheSameSituationDifferently()
    {
        var wronged = new Situation { Trust = -30f, OurGrudge = 45f, StrengthRatio = 1.2f, WealthRatio = 1f };
        Assert.Equal(Policy.DeclareWar, Statecraft.Consider(Warlord, wronged));
        Assert.Equal(Policy.Nothing, Statecraft.Consider(Peacemaker, wronged));

        var richAlly = new Situation { Pact = Pact.Alliance, Trust = 40f, StrengthRatio = 2f, WealthRatio = 2f };
        Assert.Equal(Policy.Betray, Statecraft.Consider(Warlord, richAlly));
        Assert.Equal(Policy.Nothing, Statecraft.Consider(Peacemaker, richAlly));

        wronged.TooFewToFight = true;
        Assert.NotEqual(Policy.DeclareWar, Statecraft.Consider(Warlord, wronged));
    }

    [Fact]
    public void War_RaisesWarbands_ThatFightAndComeHome()
    {
        var sim = Sim.Create(SimulationConfig.Default(42));
        int marched = 0, battles = 0;
        sim.Events.Subscribe<WarbandMarchedEvent>(_ => marched++);
        sim.Events.Subscribe<BattleEvent>(_ => battles++);
        sim.RunYears(1);
        // Keep the two largest neighbours at war until they come to blows.
        for (int season = 0; season < 16 && battles == 0; season++)
        {
            var pair = (from a in sim.Settlements.All
                        from b in sim.Settlements.All
                        where a.Id < b.Id && sim.World.Map.RegionOf(a.Center) == sim.World.Map.RegionOf(b.Center) && a.Center.StepsTo(b.Center) <= 45
                        orderby Math.Min(a.Population, b.Population) descending
                        select (a, b)).FirstOrDefault();
            if (pair.a != null && !sim.Diplomacy.Ledger.Wars.Any()) sim.Diplomacy.Ledger.DeclareWar(pair.a.Id, pair.b.Id, "a test of arms", sim.Clock.Tick);
            sim.RunDays(7);
        }
        Assert.True(marched > 0, "no warband marched");
        Assert.True(battles > 0, "no battle was fought");

        // The survivors go back to ordinary life.
        foreach (var war in sim.Diplomacy.Ledger.Wars.ToList())
            sim.Diplomacy.Ledger.MakePeace(war, WarOutcome.Stalemate, false, sim.Clock.Tick, sim.Clock.Tick + 10 * sim.Clock.TicksPerYear);
        sim.RunDays(9);
        Assert.DoesNotContain(sim.War.Warbands, b => b.War.IsOver && b.Phase != WarbandPhase.Returning);
        Assert.All(sim.Creatures.All.Where(c => c.WarbandId != 0), c => Assert.Contains(sim.War.Warbands, b => b.Id == c.WarbandId));

        var snap = sim.TakeSnapshot();
        Assert.NotEmpty(snap.Wars);
        Assert.NotEmpty(snap.Relations);
    }
}
