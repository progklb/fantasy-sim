using System.Collections.Generic;
using System.Linq;
using FantasySim.Simulation;
using FantasySim.Simulation.Creatures;
using FantasySim.Simulation.History;
using Xunit;

namespace FantasySim.Tests
{
    public class HighlightTests
    {
        private static Simulation.Simulation World(int days = 3)
        {
            var sim = Simulation.Simulation.Create(SimulationConfig.Default(7));
            sim.RunDays(days);
            return sim;
        }

        private static List<Creature> Adults(Simulation.Simulation sim) => sim.Creatures.All.Where(c => c.Species.IsSapient && c.IsAlive && c.IsAdult(sim.Clock) && c.SettlementId != 0).ToList();

        [Fact]
        public void TheShortStory_IsAPartOfTheLife_InTheSameOrder_AndKeepsTheEnd()
        {
            var sim = World(56);
            var lives = sim.Lives.All();
            Assert.NotEmpty(lives);
            foreach (var life in lives)
            {
                var all = life.Events.ToList();
                var places = life.Highlights.Select(e => all.IndexOf(e)).ToList();
                Assert.InRange(places.Count, 0, 8);
                Assert.DoesNotContain(-1, places);
                Assert.Equal(places.OrderBy(i => i), places);
                var c = sim.FindCreature(life.Id)!;
                if (all.Any(e => e.Tick == c.DeathTick && e.Text.StartsWith(c.FullName))) Assert.Contains(life.Highlights, e => e.Tick == c.DeathTick);
            }
        }

        [Fact]
        public void WhatIsRare_AndTheirOwn_CountsForMore()
        {
            var sim = World();
            var (a, b, d) = (Adults(sim)[0], Adults(sim)[1], Adults(sim)[2]);
            for (int i = 0; i < 10; i++) sim.Chronicle.Note(sim.Clock.Tick, $"{a.Label} hummed tune number {i}.", 1, null);
            sim.Chronicle.Note(sim.Clock.Tick, $"{a.Label} found the lost gate of the old kings.", 3, null);
            sim.Chronicle.Note(sim.Clock.Tick, $"{b.Label} told {d.Label} what {a.Label} had seen.", 2, null);
            var texts = sim.Lives.Of(a.Id)!.Highlights.Select(e => e.Text).ToList();
            Assert.Contains($"{a.Name} found the lost gate of the old kings.", texts);
            Assert.DoesNotContain(texts, t => t.Contains("tune number"));
            Assert.DoesNotContain(texts, t => t.Contains("had seen"));
        }

        [Fact]
        public void TheBestStories_AreDifferentStories_AndReadingThemChangesNothing()
        {
            var (sim, other) = (World(56), World(56));
            var best = sim.Lives.Best(4);
            Assert.InRange(best.Count, 1, 4);
            Assert.Equal(best.Count, best.Select(l => l.Id).Distinct().Count());
            Assert.Equal(best.Select(l => l.Greatness).OrderByDescending(g => g), best.Select(l => l.Greatness));
            Assert.Equal(best.Select(l => l.Name), sim.Lives.Best(4).Select(l => l.Name));
            sim.RunDays(7);
            other.RunDays(7);
            Assert.Equal(other.Chronicle.Entries.Select(e => e.ToString()), sim.Chronicle.Entries.Select(e => e.ToString()));
        }

        [Fact]
        public void SlayingTheDead_IsNotTheEndOfTheOneWhoDidIt()
        {
            var sim = World();
            var (hero, neighbour) = (Adults(sim)[0], Adults(sim)[1]);
            sim.Kill(neighbour, "old age");
            var bones = sim.Factory.CreateUndead(sim.Species["skeleton"], hero.Position, neighbour.FullName);
            bones.RaisedFrom = neighbour.Id;
            sim.Spawn(bones);
            sim.Kill(bones, "slain by " + hero.Label, hero);
            sim.Chronicle.Note(sim.Clock.Tick, $"{hero.Label} went home.", 1, null);
            Assert.All(sim.Lives.Of(hero.Id)!.Events, e => Assert.NotNull(e.Age));
        }
    }
}
