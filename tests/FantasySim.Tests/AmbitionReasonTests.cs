using System.Reflection;
using FantasySim.Diplomacy;
using FantasySim.Simulation;
using FantasySim.Simulation.Ambitions;
using FantasySim.Simulation.Creatures;
using FantasySim.Simulation.History;
using FantasySim.Simulation.Lore;
using FantasySim.Simulation.Saving;
using FantasySim.Simulation.Social;
using Xunit;
using Sim = FantasySim.Simulation.Simulation;

namespace FantasySim.Tests;

/// <summary>Whoever leads the dead against a village has a reason to choose that one, and every ambition says what led to it.</summary>
public class AmbitionReasonTests
{
    private readonly Sim _sim;
    private readonly Creature _wizard, _stranger;
    private readonly Settlement _home, _nearest, _other;

    public AmbitionReasonTests()
    {
        // Three villages that can reach each other, in a world where nobody wants anything unless a test says so.
        for (int seed = 1; ; seed++)
        {
            var config = SimulationConfig.Default(seed);
            config.Tuning.Ambitions.Chance = 0f;
            var sim = Sim.Create(config);
            sim.RunDays(2);
            foreach (var home in sim.Settlements.All)
            {
                var near = sim.Settlements.All.Where(v => v != home && v.Population >= 8 && v.Center.StepsTo(home.Center) <= 60 && sim.World.Map.RegionOf(v.Center) == sim.World.Map.RegionOf(home.Center))
                    .OrderBy(v => v.Center.StepsTo(home.Center)).ThenBy(v => v.Id).ToList();
                var wizard = Adults(sim, home).FirstOrDefault(c => !c.PartnerId.IsNone && c.Id != home.LeaderId && sim.Creatures.Get(c.PartnerId)!.Id != home.LeaderId);
                if (near.Count < 2 || wizard == null) continue;
                (_sim, _home, _nearest, _other, _wizard) = (sim, home, near[0], near[^1], wizard);
                _stranger = Adults(sim, _other).First();
                _sim.Factory.ApplyCalling(_wizard, Calling.Necromancer);
                Make(_wizard, "Altruism", 0.1f);
                Make(_wizard, "Aggression", 0.5f);
                Make(_wizard, "Sociability", 0.5f);
                foreach (var bond in _wizard.Relationships.All.Where(r => r.Opinion < 0f)) bond.Opinion = 0f;
                return;
            }
        }
    }

    private static List<Creature> Adults(Sim sim, Settlement s) => sim.Creatures.All.Where(c => c.SettlementId == s.Id && c.IsAlive && c.IsAdult(sim.Clock) && !c.IsElder(sim.Clock)).ToList();

    private static void Make(Creature c, string trait, float value)
        => typeof(Personality).GetField($"<{trait}>k__BackingField", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(c.Personality, value);

    private ChronicleEntry Line => _sim.Chronicle.Entries.Last(e => e.Topic == "AmbitionFormed" && e.People[0].Who == _wizard.Id);

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Grief_ChoosesTheVillageOfTheKiller_DeadOrAlive(bool killerIsAlive)
    {
        var partner = _sim.Creatures.Get(_wizard.PartnerId)!;
        _sim.Kill(partner, "slain by " + _stranger.Label, _stranger);
        if (!killerIsAlive) _sim.Kill(_stranger, "exhaustion");
        var a = _sim.Ambitions.TurnToTheDead(_wizard)!;
        Assert.Equal((AmbitionCause.Bereaved, _other.Id, partner.Id), (a.Cause, a.VillageId, a.AboutId));
        Assert.Contains(partner.Name, Line.Text);
        Assert.Contains(_other.Name, Line.Text);
        Assert.Contains($"{_stranger.Name} had killed {partner.Name}", Line.Why);
        Assert.Contains(killerIsAlive ? $"still lived in {_other.Name}" : $"died of exhaustion on the same day, so {_wizard.Name} blamed {_other.Name} instead", Line.Why);
    }

    [Fact]
    public void ABanishment_AWound_AndALostWar_AreRemembered()
    {
        _stranger.Relationships.Adjust(_wizard.Id, 0f, _sim.Clock.Tick);
        _wizard.Relationships.Adjust(_stranger.Id, -60f, _sim.Clock.Tick, hurt: Hurt.Blow);
        var wounded = _sim.Ambitions.TurnToTheDead(_wizard)!;
        Assert.Equal((AmbitionCause.Wronged, _other.Id, _stranger.Id, "attacked them"), (wounded.Cause, wounded.VillageId, wounded.AboutId, wounded.Matter));

        // Being sent away is worse than being hit.
        var end = _sim.Families.LooseEnds.Add(LooseEndKind.Banished, _wizard, _sim.Creatures.Get(_nearest.LeaderId)!, null, _sim.Clock.Tick);
        (end.Thing, end.Reason) = (_nearest.Name, "they had eaten rabbit, which is forbidden there");
        var banished = _sim.Ambitions.TurnToTheDead(_wizard)!;
        Assert.Equal((AmbitionCause.Banished, _nearest.Id), (banished.Cause, banished.VillageId));
        Assert.Contains("because they had eaten rabbit", Line.Why);
    }

    [Fact]
    public void AVillageThatLostAWar_HasPeopleWhoWantAnotherOne()
    {
        var ledger = _sim.Diplomacy.Ledger;
        foreach (var r in ledger.Relations) r.Forgive(1f);
        var war = ledger.DeclareWar(_other.Id, _home.Id, "the iron vein", _sim.Clock.Tick);
        Assert.Equal((AmbitionCause.War, _other.Id), (_sim.Ambitions.TurnToTheDead(_wizard)!.Cause, _sim.Ambitions.Of(_wizard)!.VillageId));
        ledger.MakePeace(war, WarOutcome.AttackerVictory, false, _sim.Clock.Tick, _sim.Clock.Tick + 100);
        foreach (var r in ledger.Relations) r.Forgive(1f);
        var a = _sim.Ambitions.TurnToTheDead(_wizard)!;
        Assert.Equal((AmbitionCause.Defeat, _other.Id), (a.Cause, a.VillageId));
    }

    [Fact]
    public void WithoutAGrudge_ItIsTheNearestVillage_AndTheChronicleSaysSo()
    {
        foreach (var r in _sim.Diplomacy.Ledger.Relations) r.Forgive(1f);
        var a = _sim.Ambitions.TurnToTheDead(_wizard)!;
        Assert.Equal((AmbitionCause.Nature, _nearest.Id), (a.Cause, a.VillageId));
        Assert.Matches("any harm|nothing against", Line.Text);
    }

    [Fact]
    public void TheReason_IsToldInTheirOwnLife_AndSurvivesASave()
    {
        var partner = _sim.Creatures.Get(_wizard.PartnerId)!;
        _sim.Kill(partner, "slain by " + _stranger.Label, _stranger);
        _sim.Ambitions.TurnToTheDead(_wizard);
        var file = new MemoryStream();
        WorldSave.Write(_sim, file);
        file.Position = 0;
        foreach (var sim in new[] { _sim, WorldSave.Read(file) })
        {
            var told = Assert.Single(sim.Lives.Of(_wizard.Id)!.Events, e => e.Why != null);
            Assert.Contains("had killed " + partner.Name, told.Why);
            Assert.DoesNotContain(sim.Lives.Of(partner.Id)!.Events, e => e.Why != null);
            Assert.Equal(told.Why, sim.TakeSnapshot().Creatures.First(c => c.Id == _wizard.Id.Value).Why);
        }
    }
}
