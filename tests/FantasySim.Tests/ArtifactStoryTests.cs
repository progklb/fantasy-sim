using System.IO;
using System.Linq;
using FantasySim.Core;
using FantasySim.Legends;
using FantasySim.Simulation;
using FantasySim.Simulation.Creatures;
using FantasySim.Simulation.Events;
using FantasySim.Simulation.Saving;
using Xunit;

namespace FantasySim.Tests
{
    public class ArtifactStoryTests
    {
        private readonly Simulation.Simulation _sim = Simulation.Simulation.Create(SimulationConfig.Default(7));

        private Creature[] Adults() => _sim.Creatures.All.Where(c => c.Species.IsSapient && c.IsAlive && c.IsAdult(_sim.Clock) && c.SettlementId != 0 && c.Treasure == null).ToArray();

        /// <summary>A new treasure in the hands of whoever made it or leads their village.</summary>
        private Artifact Forge()
        {
            var smith = Adults()[0];
            _sim.Artifacts.Forge(smith, _sim.Settlements.Get(smith.SettlementId)!);
            return _sim.Artifacts.Registry.All.Last();
        }

        [Fact]
        public void AStory_SaysWhoHadIt_FromWhenToWhen_AndHowTheyDiedWithIt()
        {
            _sim.RunDays(3);
            var a = Forge();
            var first = _sim.FindCreature(a.HolderId)!;
            _sim.RunDays(1);
            var (second, thief) = (Adults().First(c => c != first), Adults().Last(c => c != first));
            _sim.Artifacts.Give(a, second, ArtifactChange.Given, $"{first.Label} gave {a.Name} to {second.Label}");
            _sim.RunDays(1);
            Assert.Equal(second.Id, a.HolderId);
            _sim.Artifacts.Give(a, thief, ArtifactChange.Stolen, $"{thief.Label} stole {a.Name} from {second.Label}");
            _sim.RunDays(1);
            _sim.Artifacts.Break(a, thief.Position, $"{thief.Label} dropped {a.Name} into the fire");

            var story = _sim.Treasures.Of(a.Id)!;
            Assert.Equal(new[] { first.Id, second.Id, thief.Id }, story.Keepers.Select(k => k.HolderId));
            Assert.All(story.Keepers, k => Assert.Equal((1, 1), (k.FromYear, k.ToYear)));
            Assert.Contains(story.Events, e => e.Text.Contains(" stole "));
            Assert.Contains(story.Highlights, e => e.Tick == a.MadeTick);
            Assert.Contains("dropped", story.Highlights[^1].Text);
            Assert.Single(story.Now);
            Assert.InRange(story.Highlights.Count, 2, 8);
        }

        [Fact]
        public void WhoeverDiesWithIt_IsRememberedForIt()
        {
            _sim.RunDays(3);
            var a = Forge();
            var holder = _sim.FindCreature(a.HolderId)!;
            _sim.RunDays(1);
            _sim.Kill(holder, "old age");
            _sim.RunDays(1);
            var story = _sim.Treasures.Of(a.Id)!;
            Assert.EndsWith("who died of old age", story.Keepers[0].Text);
            Assert.True(story.Keepers.Count > 1);
            Assert.Null(story.Keepers[^1].ToYear);
        }

        [Fact]
        public void EveryTreasure_CanBeFoundByAPartOfItsName_WithoutThe()
        {
            Assert.NotEmpty(_sim.Artifacts.Registry.All);
            foreach (var a in _sim.Artifacts.Registry.All)
            {
                string bare = a.Name.StartsWith("the ") ? a.Name[4..] : a.Name;
                Assert.Contains(a, _sim.Treasures.Find(bare.ToUpperInvariant()));
                Assert.Contains(a, _sim.Treasures.Find(a.Name[..^2]));
                Assert.NotNull(_sim.Treasures.Of(a.Id));
            }
            Assert.Empty(_sim.Treasures.Find("no such thing"));
            Assert.Null(_sim.Treasures.Of(9999));
        }

        [Fact]
        public void AStory_IsTheSame_AfterSavingAndLoading()
        {
            _sim.RunDays(3);
            var a = Forge();
            _sim.RunDays(1);
            var file = new MemoryStream();
            WorldSave.Write(_sim, file);
            var loaded = WorldSave.Read(new MemoryStream(file.ToArray()));
            var (before, after) = (_sim.Treasures.Of(a.Id)!, loaded.Treasures.Of(a.Id)!);
            Assert.Equal(before.Keepers.Select(k => (k.Text, k.FromYear, k.ToYear)), after.Keepers.Select(k => (k.Text, k.FromYear, k.ToYear)));
            Assert.Equal(before.Events.Select(e => (e.Text, e.IsHighlight)), after.Events.Select(e => (e.Text, e.IsHighlight)));
            Assert.Equal(before.Now, after.Now);
        }
    }
}
