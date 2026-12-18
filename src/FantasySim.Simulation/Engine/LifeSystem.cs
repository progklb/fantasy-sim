using System;
using FantasySim.Core;
using FantasySim.Needs;
using FantasySim.Simulation.Creatures;
using FantasySim.Simulation.Events;
using FantasySim.Simulation.Species;
using FantasySim.Stats;
using FantasySim.World.Structures;

namespace FantasySim.Simulation.Engine
{
    /// <summary>
    /// The body: ageing, coming of age, need decay, temperature, harm from deprivation, healing, disease,
    /// special traits (regeneration, sunlight weakness, healing auras), pregnancy and mana.
    /// </summary>
    public sealed class LifeSystem
    {
        private readonly Simulation _sim;
        private readonly System.Collections.Generic.List<Creature> _scratch = new System.Collections.Generic.List<Creature>();

        internal LifeSystem(Simulation sim) { _sim = sim; }

        /// <summary>Hunger satisfied by one meal for a creature of this size.</summary>
        public static float MealValue(Creature c) => 0.5f / c.Species.SizeFactor;

        public void Feed(Creature c, float meals)
        {
            var hunger = c.Needs.TryGet(StandardNeeds.Hunger);
            hunger?.Satisfy(meals * MealValue(c));
        }

        public void Update(Creature c)
        {
            var clock = _sim.Clock;
            long now = clock.Tick;
            c.Status.Expire(now);

            if (now - c.BirthTick > c.LifespanTicks)
            {
                _sim.Kill(c, c.IsUndead ? "crumbled to dust" : "old age");
                return;
            }

            if (c.Species.IsSapient && c.Calling == Calling.None && c.IsAdult(clock)) ComeOfAge(c);

            float speed = c.Species.Speed;
            if (c.IsElder(clock)) speed *= 0.8f;
            if (c.IsInfant(clock)) speed *= 0.75f;

            if (!c.IsUndead)
            {
                UpdateNeeds(c);
                if (!c.IsAlive) return;
                if (c.Needs.Satisfaction(StandardNeeds.Hunger) < 0.1f || c.Needs.Satisfaction(StandardNeeds.Rest) < 0.1f) speed *= 0.7f;
            }

            UpdateBody(c);
            if (!c.IsAlive) return;

            if (c.Pregnancy != null && now >= c.Pregnancy.DueTick) _sim.Reproduction.GiveBirth(c);

            if (c.Mana.HasMagic)
            {
                float m = 1f + _sim.World.Map[c.Position].LeyEnergy;
                var tower = _sim.World.Structures.Nearest(c.Position, 2, s => s.Kind == StructureKind.WizardTower && s.IsComplete);
                if (tower != null) m += 1.5f;
                c.Mana.Regenerate(1f, m);
            }

            c.MovePoints = c.IsSleeping ? 0f : Math.Min(c.MovePoints + speed, speed * 1.5f);
        }

        private void ComeOfAge(Creature c)
        {
            var calling = _sim.Factory.ChooseCalling(c);
            _sim.Factory.ApplyCalling(c, calling);
            if (calling != Calling.Commoner) _sim.Events.Publish(new CallingEvent(_sim.Clock.Tick, c, calling));
            // Leave the mother's side.
            if (c.LeaderId == c.MotherId) c.LeaderId = EntityId.None;
        }

        private void UpdateNeeds(Creature c)
        {
            var clock = _sim.Clock;
            var world = _sim.World;
            var s = c.Species;
            float felt = world.FeltTemperature(c.Position, clock);
            float coldRes = (c.Genome.Get(Creatures.GeneKeys.ColdResistance) - 0.5f) * 10f;
            float comfortMin = s.ComfortMin - coldRes;
            bool adult = c.IsAdult(clock);
            bool infant = c.IsInfant(clock);
            bool hibernating = c.IsSleeping && s.Has(Trait.Hibernates) && clock.Season == Season.Winter;
            bool blessed = c.Status.Has(StatusKind.Blessed);

            // Huddling with company softens the cold.
            if (felt < comfortMin)
            {
                _sim.Creatures.Near(c.Position, 1, _scratch, c);
                int huddle = 0;
                foreach (var o in _scratch) if (o.Species == c.Species || o.Id == c.PartnerId) huddle++;
                felt += Math.Min(3, huddle) * 1.5f;
            }

            float harm = c.Needs.Tick(1f, need =>
            {
                var d = need.Definition;
                float m = blessed ? 0.75f : 1f;
                if (d == StandardNeeds.Hunger)
                {
                    if (hibernating) return 0.12f;
                    if (c.IsSleeping) m *= 0.6f;
                    if (c.Pregnancy != null) m *= 1.3f;
                    if (infant) m *= 0.6f;
                    return m;
                }
                if (d == StandardNeeds.Thirst)
                {
                    if (hibernating) return 0.1f;
                    if (c.IsSleeping) m *= 0.6f;
                    if (felt > s.ComfortMax) m *= 1f + (felt - s.ComfortMax) / 8f;
                    return m;
                }
                if (d == StandardNeeds.Rest) return c.IsSleeping ? 0f : m;
                if (d == StandardNeeds.Warmth) return felt >= comfortMin ? 0f : MathUtil.Clamp((comfortMin - felt) / 8f, 0.3f, 4f);
                if (d == StandardNeeds.Libido) return adult && c.Pregnancy == null ? m : 0f;
                if (d == StandardNeeds.Safety) return 0f;
                return m;
            });

            // Recovery
            if (c.IsSleeping) c.Needs.TryGet(StandardNeeds.Rest)?.Satisfy(world.IsSheltered(c.Position) ? 0.16f : 0.11f);
            if (felt >= comfortMin) c.Needs.TryGet(StandardNeeds.Warmth)?.Satisfy(0.2f);
            c.Needs.TryGet(StandardNeeds.Safety)?.Satisfy(0.06f);
            if (!adult) c.Needs.TryGet(StandardNeeds.Libido)?.Set(1f);

            // Infants nurse from a nearby mother.
            if (infant && !s.IsSapient || infant && c.Inventory.Food <= 0f)
            {
                var mother = _sim.Creatures.Get(c.MotherId);
                if (mother != null && mother.Position.StepsTo(c.Position) <= 2 && mother.Needs.Satisfaction(StandardNeeds.Hunger) > 0.25f)
                {
                    c.Needs.TryGet(StandardNeeds.Hunger)?.Satisfy(0.035f);
                    mother.Needs.TryGet(StandardNeeds.Hunger)?.Satisfy(-0.012f);
                }
            }

            if (harm > 0f)
            {
                c.Damage(harm);
                if (c.HitPoints <= 0f) _sim.Kill(c, CauseFor(c));
            }
            if (felt > s.ComfortMax + 25f)
            {
                c.Damage((felt - s.ComfortMax - 25f) * 0.3f);
                if (c.HitPoints <= 0f) _sim.Kill(c, "burned to death");
            }
        }

        private static string CauseFor(Creature c)
        {
            Needs.Need? worst = null;
            foreach (var n in c.Needs)
                if (n.Definition.HarmPerHour > 0f && n.IsCritical && (worst == null || n.Satisfaction < worst.Satisfaction)) worst = n;
            if (worst == null) return "wounds";
            var d = worst.Definition;
            if (d == StandardNeeds.Hunger) return "starvation";
            if (d == StandardNeeds.Thirst) return "thirst";
            if (d == StandardNeeds.Warmth) return "the cold";
            if (d == StandardNeeds.Rest) return "exhaustion";
            return "neglect";
        }

        private void UpdateBody(Creature c)
        {
            var clock = _sim.Clock;
            long now = clock.Tick;
            var s = c.Species;

            // Natural healing when fed and watered.
            if (!c.IsUndead && c.HitPoints < c.MaxHitPoints &&
                c.Needs.Satisfaction(StandardNeeds.Hunger) > 0.3f && c.Needs.Satisfaction(StandardNeeds.Thirst) > 0.3f)
            {
                float heal = c.MaxHitPoints / 96f * (c.IsSleeping ? 2f : 1f) * (1f + Math.Max(0, c.Abilities.Modifier(Ability.Constitution)) * 0.2f);
                c.Heal(heal);
            }
            if (s.Has(Trait.Regeneration)) c.Heal(2f);
            if (c.Status.Has(StatusKind.Regenerating)) c.Heal(1f);

            if (s.Has(Trait.SunlightWeakness) && clock.Daylight > 0.5f && !_sim.World.IsSheltered(c.Position)
                && _sim.World.Weather.Current == World.Climate.WeatherKind.Clear)
            {
                c.Damage(4f);
                c.Activity = "smoking in the sunlight";
                c.Brain?.Interrupt();
                if (c.HitPoints <= 0f) { _sim.Kill(c, "turned to stone by the sun"); return; }
            }

            if (c.Status.Has(StatusKind.Diseased))
            {
                c.Damage(0.35f);
                if (c.HitPoints <= 0f) { _sim.Kill(c, "plague"); return; }
                if (now % 3 == 0)
                {
                    _sim.Creatures.Near(c.Position, 1, _scratch, c);
                    foreach (var o in _scratch)
                    {
                        if (o.IsUndead || o.Species.Has(Trait.Hardy) || o.Status.Has(StatusKind.Diseased)) continue;
                        if (_sim.Rng.Chance(0.08f)) o.Status.Apply(StatusKind.Diseased, now + clock.TicksPerDay * 6);
                    }
                }
                // The hardy shake it off sooner.
                if (_sim.Rng.Chance(0.004f * (1 + Math.Max(0, c.Abilities.Modifier(Ability.Constitution))))) c.Status.Remove(StatusKind.Diseased);
            }

            if (s.Has(Trait.HealingAura) && now % 4 == 0)
            {
                _sim.Creatures.Near(c.Position, 2, _scratch, c);
                foreach (var o in _scratch)
                {
                    if (o.IsUndead) continue;
                    o.Heal(2f);
                    if (o.Status.Has(StatusKind.Diseased) && _sim.Rng.Chance(0.1f)) o.Status.Remove(StatusKind.Diseased);
                }
            }
        }
    }
}
