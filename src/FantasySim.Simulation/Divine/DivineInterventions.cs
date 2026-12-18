using System;
using System.Collections.Generic;
using System.Linq;
using FantasySim.Core;
using FantasySim.Simulation.Creatures;
using FantasySim.Simulation.Events;
using FantasySim.World.Climate;
using FantasySim.World.Structures;

namespace FantasySim.Simulation.Divine
{
    /// <summary>
    /// A command that changes the world from outside, applied at the start of the next step.
    /// Commands are the safe way for a UI (or another thread) to act on the simulation.
    /// </summary>
    public interface IDivineCommand
    {
        void Execute(Simulation sim);
    }

    /// <summary>A command built from a delegate.</summary>
    public sealed class DivineCommand : IDivineCommand
    {
        private readonly Action<Simulation> _action;
        public DivineCommand(Action<Simulation> action) { _action = action; }
        public void Execute(Simulation sim) => _action(sim);
    }

    /// <summary>
    /// The powers of a god. Every method queues a command, so it is safe to call from a UI thread.
    /// Mortals who witness miracles gain faith (or fear).
    /// </summary>
    public sealed class DivineInterventions
    {
        private readonly Simulation _sim;
        private long _bountyUntil = -1, _famineUntil = -1;

        /// <summary>Total divine acts performed, benevolent and malevolent.</summary>
        public int Blessings { get; private set; }
        public int Wraths { get; private set; }

        internal DivineInterventions(Simulation sim)
        {
            _sim = sim;
            sim.Events.Subscribe<NewYearEvent>(_ => { });
            sim.Events.Subscribe<SeasonChangedEvent>(_ => ExpireEffects());
        }

        // ---------------- Benevolent ----------------

        /// <summary>Fully heals a mortal and blesses them for a season.</summary>
        public void Bless(EntityId id) => Enqueue(sim =>
        {
            var c = sim.Creatures.Get(id); if (c == null) return;
            c.Heal(c.MaxHitPoints);
            c.Status.Remove(StatusKind.Diseased);
            c.Status.Remove(StatusKind.Cursed);
            c.Status.Apply(StatusKind.Blessed, sim.Clock.Tick + sim.Clock.TicksPerDay * sim.Clock.DaysPerSeason);
            Witness(sim, c.Position, 0.15f);
            Act(sim, $"A golden light descended upon {c.Label}. The gods have blessed them.", c.Position, good: true);
        });

        /// <summary>Awakens the gift of magic in a mortal.</summary>
        public void GrantMagic(EntityId id, Calling calling = Calling.Wizard) => Enqueue(sim =>
        {
            var c = sim.Creatures.Get(id); if (c == null || !c.Species.IsSapient) return;
            c.IsGifted = true;
            sim.Factory.ApplyCalling(c, calling);
            Act(sim, $"{c.Label} awoke from a dream of stars, filled with arcane power. They are now a {calling.ToString().ToLowerInvariant()}.", c.Position, good: true);
        });

        /// <summary>Plants grow twice as fast for a number of days.</summary>
        public void Bounty(int days) => Enqueue(sim =>
        {
            sim.World.Ecology.GrowthMultiplier = 2f;
            _bountyUntil = sim.Clock.Tick + days * sim.Clock.TicksPerDay;
            foreach (var t in sim.World.Map.AllTiles) t.Plant?.Grow(t.Plant.Spec.MaxBiomass * 0.3f);
            Act(sim, "The land bloomed with unnatural plenty. A season of bounty has begun.", null, good: true);
        });

        public void SendRain(int hours = 24) => Enqueue(sim =>
        {
            sim.World.Weather.Force(WeatherKind.Rain, hours, sim.Clock.Tick);
            Act(sim, "The heavens opened and rain fell upon the land.", null, good: true);
        });

        /// <summary>Brings a dead creature back to life, if its body is not long gone.</summary>
        public void Resurrect(EntityId id) => Enqueue(sim =>
        {
            var dead = sim.Dead.FirstOrDefault(d => d.Id == id);
            if (dead == null || dead.DeathTick < sim.Clock.Tick - sim.Clock.TicksPerYear) return;
            var reborn = sim.Factory.CreateFounder(dead.Species, dead.Position, dead.AgeYears(sim.Clock) - 0.01f, dead.FamilyName);
            reborn.Name = dead.Name;
            reborn.Epithet = "the Returned";
            if (dead.Species.IsSapient) sim.Factory.ApplyCalling(reborn, dead.Calling == Calling.None ? sim.Factory.ChooseCalling(reborn) : dead.Calling);
            sim.Spawn(reborn);
            Witness(sim, dead.Position, 0.4f);
            Act(sim, $"{dead.Name} rose from death, called back by the gods.", dead.Position, good: true);
        });

        /// <summary>Creates new creatures at a location.</summary>
        public void Spawn(string speciesId, GridPoint at, int count = 1) => Enqueue(sim =>
        {
            var species = sim.Species.TryGet(speciesId); if (species == null) return;
            for (int i = 0; i < count; i++)
            {
                var c = sim.Factory.CreateFounder(species, at, species.MaturityYears + 1f);
                if (species.IsSapient) sim.Factory.ApplyCalling(c, sim.Factory.ChooseCalling(c));
                sim.Spawn(c);
            }
            Act(sim, $"{count} {(count == 1 ? species.Name.ToLowerInvariant() : species.Plural.ToLowerInvariant())} appeared from nowhere at {at}.", at, good: true);
        });

        // ---------------- Malevolent ----------------

        /// <summary>Strikes a mortal with lightning.</summary>
        public void Smite(EntityId id) => Enqueue(sim =>
        {
            var c = sim.Creatures.Get(id); if (c == null) return;
            Witness(sim, c.Position, 0.25f);
            sim.World.Ecology.Ignite(c.Position, sim.Clock.Tick, sim.Events, "divine lightning");
            Act(sim, $"Lightning struck {c.Label} from a clear sky.", c.Position, good: false);
            sim.Combat.DealDamage(null, c, 40f + c.MaxHitPoints * 0.5f, "struck down by the gods");
        });

        public void Curse(EntityId id) => Enqueue(sim =>
        {
            var c = sim.Creatures.Get(id); if (c == null) return;
            c.Status.Apply(StatusKind.Cursed, sim.Clock.Tick + sim.Clock.TicksPerYear);
            Act(sim, $"A shadow fell over {c.Label}. They are cursed.", c.Position, good: false);
        });

        public void Plague(EntityId id) => Enqueue(sim =>
        {
            var c = sim.Creatures.Get(id); if (c == null) return;
            c.Status.Apply(StatusKind.Diseased, sim.Clock.Tick + sim.Clock.TicksPerDay * 10);
            sim.Events.Publish(new OutbreakEvent(sim.Clock.Tick, c));
            Wraths++;
        });

        /// <summary>Withers plants for a number of days.</summary>
        public void Famine(int days) => Enqueue(sim =>
        {
            sim.World.Ecology.GrowthMultiplier = 0.15f;
            _famineUntil = sim.Clock.Tick + days * sim.Clock.TicksPerDay;
            foreach (var t in sim.World.Map.AllTiles) t.Plant?.Harvest(t.Plant.Biomass * 0.6f);
            Act(sim, "Blight swept the land. Crops withered and fruit rotted on the branch.", null, good: false);
        });

        public void Wildfire(GridPoint at) => Enqueue(sim =>
        {
            sim.World.Ecology.Ignite(at, sim.Clock.Tick, sim.Events, "the wrath of the gods");
            foreach (var n in at.Neighbours()) sim.World.Ecology.Ignite(n, sim.Clock.Tick, sim.Events, "the wrath of the gods");
            Wraths++;
        });

        /// <summary>A meteor: devastates a radius, kills, burns and leaves ley energy behind.</summary>
        public void Meteor(GridPoint at, int radius = 3) => Enqueue(sim =>
        {
            Act(sim, $"A star fell from the sky at {at}!", at, good: false);
            Witness(sim, at, 0.3f);
            foreach (var c in sim.Creatures.Near(at, radius).ToList())
                sim.Combat.DealDamage(null, c, 60f - c.Position.StepsTo(at) * 12f, "killed by a falling star");
            foreach (var s in sim.World.Structures.Near(at, radius).ToList()) s.Damage(500f);
            foreach (var t in sim.World.Map.TilesInRadius(at, radius))
            {
                sim.World.Ecology.Ignite(t.Position, sim.Clock.Tick, sim.Events, "a falling star");
                t.SetLeyEnergy(Math.Max(t.LeyEnergy, 0.8f));
            }
        });

        /// <summary>Shifts the climate by some degrees (negative for an endless winter).</summary>
        public void ShiftClimate(float degrees) => Enqueue(sim =>
        {
            sim.World.Weather.ClimateShift += degrees;
            Act(sim, degrees < 0 ? "A bitter chill crept into the world." : "The world grew warmer.", null, good: degrees > 0);
        });

        /// <summary>Queue any custom act.</summary>
        public void Custom(Action<Simulation> act) => Enqueue(act);

        // ---------------- Internals ----------------

        private void Enqueue(Action<Simulation> a) => _sim.Enqueue(new DivineCommand(a));

        private void Act(Simulation sim, string text, GridPoint? at, bool good)
        {
            if (good) Blessings++; else Wraths++;
            sim.Events.Publish(new DivineActEvent(sim.Clock.Tick, text, at));
        }

        private static void Witness(Simulation sim, GridPoint at, float faith)
        {
            foreach (var w in sim.Creatures.Near(at, 10))
                if (w.Species.IsSapient) w.Faith = Math.Min(1f, w.Faith + faith);
        }

        private void ExpireEffects()
        {
            long now = _sim.Clock.Tick;
            if (_bountyUntil >= 0 && now >= _bountyUntil) { _sim.World.Ecology.GrowthMultiplier = 1f; _bountyUntil = -1; }
            if (_famineUntil >= 0 && now >= _famineUntil) { _sim.World.Ecology.GrowthMultiplier = 1f; _famineUntil = -1; }
        }

        internal void DailyUpdate() => ExpireEffects();
    }
}
