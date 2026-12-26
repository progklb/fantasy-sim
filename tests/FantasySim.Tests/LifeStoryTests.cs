using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using FantasySim.Core;
using FantasySim.Simulation;
using FantasySim.Simulation.Creatures;
using FantasySim.Simulation.Events;
using FantasySim.Simulation.History;
using FantasySim.Simulation.Saving;
using FantasySim.Simulation.Social;
using Xunit;

namespace FantasySim.Tests
{
    public class LifeStoryTests
    {
        private static Simulation.Simulation World(int days = 3)
        {
            var sim = Simulation.Simulation.Create(SimulationConfig.Default(7));
            sim.RunDays(days);
            return sim;
        }

        private static List<Creature> Adults(Simulation.Simulation sim) => sim.Creatures.All.Where(c => c.Species.IsSapient && c.IsAlive && c.IsAdult(sim.Clock) && c.SettlementId != 0).ToList();

        [Theory]
        [InlineData("Balak, their son, asked Gimin Oakforge.", "Balak", true)]
        [InlineData("Balak Redfang asked Gimin Oakforge.", "Balak", false)]
        [InlineData("Balakan asked Gimin Oakforge.", "Balak", false)]
        [InlineData("They took Gimin Oakforge's boots.", "Gimin Oakforge", true)]
        [InlineData("Gimin Oakforger was there.", "Gimin Oakforge", false)]
        public void Names_AreOnlyFoundWhole(string text, string name, bool expected) => Assert.Equal(expected, Casting.IsNamedIn(text, name));

        [Fact]
        public void ALineAboutTwoPeople_BelongsToBothLives_AndNobodyElses()
        {
            var sim = World();
            var (a, b, c) = (Adults(sim)[0], Adults(sim)[1], Adults(sim)[2]);
            sim.Chronicle.Note(sim.Clock.Tick, $"{a.Label} taught {b.Label} to whistle.", 1, null);
            Assert.Contains(sim.Lives.Of(a.Id)!.Events, e => e.Text == $"{a.Name} taught {b.Label} to whistle.");
            Assert.Contains(sim.Lives.Of(b.Id)!.Events, e => e.Text == $"{a.Label} taught {b.Name} to whistle.");
            Assert.DoesNotContain(sim.Lives.Of(c.Id)!.Events, e => e.Text.Contains("to whistle"));
        }

        [Fact]
        public void ThoseWhoFought_HaveTheBattleInTheirLives_AlsoWhenItDoesNotNameThem()
        {
            var sim = World();
            var ours = Adults(sim).GroupBy(c => c.SettlementId).First(g => g.Count() >= 5);
            var theirs = Adults(sim).GroupBy(c => c.SettlementId).First(g => g.Key != ours.Key && g.Count() >= 5);
            var (from, to) = (sim.Settlements.Get(ours.Key)!, sim.Settlements.Get(theirs.Key)!);
            var war = sim.Diplomacy.Ledger.DeclareWar(from.Id, to.Id, "a poisoned well", sim.Clock.Tick);
            var raiders = ours.Take(4).ToList();
            var band = new Warband(9001, war, from.Id, raiders[0].Id, sim.Clock.Tick) { StartingSize = 4, Resisted = true };
            foreach (var r in raiders) band.MemberIds.Add(r.Id);
            sim.Events.Publish(new BattleBeganEvent(sim.Clock.Tick, band, from, to, raiders, theirs.ToList()));
            var fallen = raiders[2];
            sim.Kill(fallen, "slain by " + theirs.First().Label, theirs.First());
            sim.Step();
            sim.Events.Publish(new BattleEvent(sim.Clock.Tick, band, from, to, false));

            Assert.Contains(sim.Lives.Of(raiders[1].Id)!.Events, e => e.Text.EndsWith($"{raiders[1].Name} was one of those who came from {from.Name}."));
            Assert.Contains(sim.Lives.Of(theirs.Last().Id)!.Events, e => e.Text.EndsWith($"{theirs.Last().Name} was there, on the side of {to.Name}."));
            var last = sim.Lives.Of(fallen.Id)!.Events.Where(e => e.Age != null).Reverse().Take(2).ToList();
            Assert.Contains("was slain by", last[0].Text); // first the battle, then the death
            Assert.Contains(from.Name + " came to " + to.Name, last[1].Text);
        }

        [Fact]
        public void ADeathInTheFamily_SaysWhoItWas_AndLifeGoesOnAfterwards()
        {
            var sim = World();
            var parent = Adults(sim).First(c => c.Children.Any(k => sim.Creatures.Get(k)?.IsAlive == true));
            var child = sim.Creatures.Get(parent.Children.First(k => sim.Creatures.Get(k)?.IsAlive == true))!;
            sim.Kill(parent, "plague", null);
            Assert.Contains(sim.Lives.Of(child.Id)!.Events, e => e.Text.StartsWith($"Their {Kinship.WordFor(parent, child)}, {parent.FullName}"));

            sim.RunDays(1);
            sim.Chronicle.Note(sim.Clock.Tick, $"Somebody put flowers on the grave of {parent.FullName}.", 1, null);
            var life = sim.Lives.Of(parent.Id)!;
            Assert.Equal("Afterwards", life.Chapters.Last().Title);
            Assert.Null(life.Chapters.Last().Events.Last().Age);
            Assert.Empty(life.Now);
            Assert.Contains("died of plague", life.Summary);
        }

        [Fact]
        public void ALineAboutANamesake_IsAboutTheLivingOne()
        {
            var sim = World();
            var (dead, living) = (Adults(sim)[0], Adults(sim)[1]);
            sim.Kill(dead, "plague", null);
            sim.Step();
            typeof(Creature).GetProperty("Name")!.SetValue(living, dead.Name);
            living.FamilyName = dead.FamilyName;
            sim.Chronicle.Note(sim.Clock.Tick, $"{living.Name} {living.FamilyName} found a hat.", 1, null);
            Assert.Contains(sim.Lives.Of(living.Id)!.Events, e => e.Text.Contains("found a hat"));
            Assert.DoesNotContain(sim.Lives.Of(dead.Id)!.Events, e => e.Text.Contains("found a hat"));
        }

        [Fact]
        public void EveryLife_ReadsWell_AndReadingChangesNothing()
        {
            var (read, unread) = (World(), World());
            for (int season = 0; season < 6; season++)
            {
                read.RunDays(7);
                unread.RunDays(7);
                read.Lives.All();
            }
            Assert.Equal(unread.Chronicle.Entries.Select(e => e.ToString()), read.Chronicle.Entries.Select(e => e.ToString()));

            var lives = read.Lives.All();
            Assert.True(lives.Count > 10);
            foreach (var life in lives)
            {
                Assert.Matches("^An? .*[.]$", life.Summary);
                Assert.Equal(life.Events.Select(e => e.Tick).OrderBy(t => t), life.Events.Select(e => e.Tick));
                foreach (var e in life.Events)
                {
                    Assert.Matches("^[A-Z\"].*[.!?\"]$", e.Text);
                    Assert.DoesNotContain("  ", e.Text);
                    Assert.DoesNotContain("..", e.Text);
                    Assert.DoesNotContain("{", e.Text);
                }
            }
            Assert.Equal(lives[0].Id, read.Lives.Of(read.Lives.Find(lives[0].Name)[0].Id)!.Id);

            var file = new MemoryStream();
            WorldSave.Write(read, file);
            var loaded = WorldSave.Read(new MemoryStream(file.ToArray()));
            string Text(LifeStory l) => l.Name + l.Summary + string.Join("|", l.Family.Concat(l.Now).Concat(l.Events.Select(e => e.Date + e.Age + e.Text)));
            Assert.Equal(lives.Select(Text), loaded.Lives.All().Select(Text));

            // A world from before the chronicle knew who a line is about still has lives in it.
            foreach (var e in loaded.Chronicle.Entries) typeof(ChronicleEntry).GetField("_people", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(e, null);
            file = new MemoryStream();
            WorldSave.Write(loaded, file);
            var old = WorldSave.Read(new MemoryStream(file.ToArray()));
            Assert.Contains(old.Lives.Of(lives[0].Id)!.Events, e => e.Text.Contains(lives[0].Name.Split(' ')[0]));
        }
    }
}
