using FantasySim.Core;
using FantasySim.Legends;
using FantasySim.Simulation;
using FantasySim.Simulation.Events;
using Groundwork.Foundation;
using Xunit;
using Sim = FantasySim.Simulation.Simulation;

namespace FantasySim.Tests;

public class LegendTests
{
    private static readonly EntityId Anna = new(1), Bran = new(2);

    [Fact]
    public void Artifact_IsAlwaysInOnePlace_AndRemembersItsPast()
    {
        var registry = new ArtifactRegistry();
        var sword = registry.Create("Oathedge", ArtifactKind.Sword, "forged by Anna", 2, 0);
        sword.GiveTo(Anna, 0, "first borne by Anna");
        Assert.Same(sword, Assert.Single(registry.HeldBy(Anna)));

        sword.GiveTo(Bran, 5, "stolen by Bran");
        Assert.Empty(registry.HeldBy(Anna));

        sword.LeaveAt(new GridPoint(3, 4), buried: true, 9, "buried with Bran");
        Assert.Equal(ArtifactState.Buried, sword.State);
        Assert.Empty(registry.HeldBy(Bran));
        Assert.Equal(new GridPoint(3, 4), sword.RestingPlace);

        sword.Enshrine(7, 12, "kept by the village");
        Assert.Same(sword, Assert.Single(registry.KeptBy(7)));
        Assert.Equal(new[] { "forged by Anna", "first borne by Anna", "stolen by Bran", "buried with Bran", "kept by the village" }, sword.History.Select(h => h.Text));
    }

    [Fact]
    public void ArtifactNames_AreNeverRepeated()
    {
        var rng = new Rng(3);
        var names = new HashSet<string>();
        for (int i = 0; i < 40; i++) Assert.True(names.Add(ArtifactNames.ForSlayer("troll", rng, names.Contains)));
    }

    [Fact]
    public void Tales_GrowInTheTelling_ButTheTruthStays()
    {
        var book = new TaleBook();
        var tale = book.Add(Anna, "Anna", new Deed("slew {0}", "a troll", "trolls", 1), 50, 4, 20f, 0);
        Assert.Equal("Anna slew a troll", tale.Told);
        var rng = new Rng(5);
        for (int i = 0; i < 200; i++) tale.Tell(1f, rng);
        Assert.True(tale.IsEmbellished);
        Assert.True(tale.ToldCount > 1);
        Assert.Equal("Anna slew a troll", tale.Truth);
    }

    [Theory]
    [InlineData(1, 0, "Anna slew a troll")]
    [InlineData(1, 40, "Anna slew forty-one trolls")]
    [InlineData(60, 50, "Anna slew a hundred and ten trolls")]
    [InlineData(60, 500, "Anna slew a hundred and ten trolls")]
    public void Tales_StopGrowing_AtTheirOwnLimit(int truth, int mostAdded, string start)
    {
        var tale = new TaleBook().Add(Anna, "Anna", new Deed("slew {0}", "a troll", "trolls", truth), mostAdded, 4, 20f, 0);
        var rng = new Rng(5);
        for (int i = 0; i < 2000; i++) { tale.Tell(1f, rng); Assert.InRange(tale.ToldCount, truth, truth + Math.Min(mostAdded, Tale.MostAdded)); }
        Assert.StartsWith(start, tale.Told);
    }

    [Fact]
    public void Tales_CanGetTheReasonWrong_AndTheTruthRemembersIt()
    {
        var deed = new Deed("slew {0}", "a troll", "trolls", 1) { Scene = "in a storm", Motive = Motive.Revenge, Because = "to avenge Bran" };
        var tale = new TaleBook().Add(Anna, "Anna", deed, 0, 4, 20f, 0);
        Assert.Equal("Anna slew a troll in a storm to avenge Bran", tale.Told);
        var rng = new Rng(5);
        var seen = new HashSet<Embellishment>();
        for (int i = 0; i < 500; i++)
        {
            string before = tale.Told;
            var change = tale.Tell(1f, rng);
            seen.Add(change);
            Assert.Equal(change != Embellishment.None, before != tale.Told);
        }
        Assert.Contains(Embellishment.Motive, seen);
        Assert.NotEqual(Motive.Revenge, tale.ToldMotive);
        Assert.DoesNotContain("avenge", tale.Told);
        Assert.Equal("Anna slew a troll in a storm to avenge Bran", tale.Truth);
    }

    [Fact]
    public void Tales_AreForgotten_WhenNobodyTellsThem()
    {
        var book = new TaleBook();
        book.Add(Anna, "Anna", new Deed("slew {0}", "a wolf", "wolves", 2), 50, 4, 20f, 0);
        var other = book.Add(Bran, "Bran", new Deed("slew {0}", "a dragon", "dragons", 1), 50, 5, 60f, 0);
        other.SpreadTo(4);
        book.ForgetCommunity(4);
        Assert.Equal("Anna slew two wolves", Assert.Single(book.Fade(0.1f)).Told); // its only village is gone
        Assert.Same(other, Assert.Single(book.Tales));
        for (int i = 0; i < 40; i++) book.Fade(0.1f);
        Assert.Empty(book.Tales);
    }

    [Fact]
    public void Saga_CoversEveryYearOnce_AndNamesAgesAfterWhatMattered()
    {
        var events = new[]
        {
            new SagaEvent(2, 1f, "Oakford was founded."),
            new SagaEvent(3, 4f, "plague came to Oakford.", "the Plague Years"),
            new SagaEvent(8, 6f, "Oakford went to war with Elmhill.", "the War of the Well", true),
            new SagaEvent(9, 3f, "Oakford won."),
        };
        var eras = SagaBuilder.Build(events, 14);
        Assert.Equal(new[] { "the Plague Years", "the War of the Well" }, eras.Select(e => e.Title));
        Assert.Equal(1, eras[0].FromYear);
        Assert.Equal(eras[0].ToYear + 1, eras[1].FromYear);
        Assert.Equal(14, eras[1].ToYear);
        Assert.Equal("In year 8, Oakford went to war with Elmhill. The next year, Oakford won.", eras[1].Tell());
    }

    [Fact]
    public void World_MakesArtifacts_AndNeverLosesTrackOfThem()
    {
        var sim = Sim.Create(SimulationConfig.Default(42));
        int changes = 0;
        sim.Events.Subscribe<ArtifactEvent>(_ => changes++);
        for (int season = 0; season < 20; season++)
        {
            sim.RunDays(7);
            foreach (var a in sim.Artifacts.Registry.All.Where(a => a.State == ArtifactState.Held))
            {
                var holder = sim.FindCreature(a.HolderId);
                Assert.NotNull(holder);
                Assert.True(holder!.IsAlive, $"{a.Name} is held by the dead");
                if (holder.Species.IsSapient) Assert.Same(a, holder.Treasure);
            }
            Assert.All(sim.Creatures.All.Where(c => c.Treasure != null), c => Assert.Equal(c.Id, c.Treasure!.HolderId));
        }
        Assert.NotEmpty(sim.Artifacts.Registry.All);
        Assert.True(changes >= sim.Artifacts.Registry.All.Count);

        var snap = sim.TakeSnapshot();
        Assert.Equal(sim.Artifacts.Registry.All.Count, snap.Artifacts.Count);
        Assert.All(snap.Artifacts, a => Assert.NotEmpty(a.History));
        Assert.NotEmpty(sim.Saga.Tell());
    }
}
