using System;
using System.Collections.Generic;
using FantasySim.Magic;
using FantasySim.Simulation.Creatures;
using FantasySim.Simulation.Events;
using FantasySim.Simulation.Social;
using FantasySim.Stats;
using FantasySim.World.Climate;
using FantasySim.World.Structures;
using Groundwork.Dice;
using Groundwork.Foundation;

namespace FantasySim.Simulation.Arcana
{
    /// <summary>Casts spells and applies their effects to the world.</summary>
    public sealed class SpellEffects
    {
        private readonly Simulation _sim;
        private readonly List<Creature> _scratch = new List<Creature>();

        internal SpellEffects(Simulation sim) { _sim = sim; }

        /// <summary>Attempts to cast; returns true when the spell took effect.</summary>
        public bool TryCast(Creature caster, SpellDefinition spell, Creature? target, GridPoint location)
        {
            long now = _sim.Clock.Tick;
            int bonus = caster.CastingBonus + (_sim.World.Map[caster.Position].LeyEnergy > 0.3f ? 1 : 0);
            var outcome = Casting.TryCast(spell, caster.Spells, caster.Mana, bonus, now, _sim.Rng);
            if (outcome == CastOutcome.OnCooldown || outcome == CastOutcome.NotEnoughMana || outcome == CastOutcome.Unknown) return false;

            caster.Skills.Practice(Skill.Arcana, 2f, caster.Abilities);
            _sim.Events.Publish(new SpellCastEvent(now, caster, spell, target, location, outcome));
            if (outcome != CastOutcome.Success) return true; // fizzled, but the attempt used the turn

            int levels = caster.GainExperience(4f);
            if (levels > 0)
            {
                _sim.Factory.LearnSpells(caster);
                _sim.Events.Publish(new LevelUpEvent(now, caster, caster.Level));
            }
            Apply(caster, spell, target, location);
            return true;
        }

        private void Apply(Creature caster, SpellDefinition spell, Creature? target, GridPoint location)
        {
            var rng = _sim.Rng;
            long now = _sim.Clock.Tick;
            int mod = caster.Abilities.Modifier(spell.CastingAbility);
            switch (spell.Id)
            {
                case "firebolt":
                    if (target == null) break;
                    _sim.Combat.DealDamage(caster, target, new DiceRoll(2, 10).Roll(rng) + Math.Max(0, mod), "burned by " + caster.Label + "'s firebolt");
                    if (rng.Chance(0.2f)) _sim.World.Ecology.Ignite(target.Position, now, _sim.Events, "a stray firebolt");
                    break;
                case "drain":
                    if (target == null) break;
                    int drained = new DiceRoll(2, 6).Roll(rng) + Math.Max(0, mod);
                    _sim.Combat.DealDamage(caster, target, drained, "drained of life by " + caster.Label);
                    caster.Heal(drained);
                    break;
                case "kindle":
                    if (_sim.World.Structures.CanBuildAt(location))
                    {
                        var fire = new Structure(_sim.Ids.Next(), StructureKind.Campfire, location, caster.Id, now) { Name = "magical fire" };
                        fire.CompleteInstantly();
                        fire.Fuel = 18f;
                        _sim.World.Structures.Add(fire);
                    }
                    break;
                case "ward":
                    caster.Status.Apply(StatusKind.Warded, now + _sim.Clock.TicksPerDay);
                    break;
                case "cure":
                    if (target == null) break;
                    target.Heal(new DiceRoll(2, 8).Roll(rng) + Math.Max(1, mod));
                    break;
                case "bless":
                    (target ?? caster).Status.Apply(StatusKind.Blessed, now + _sim.Clock.TicksPerDay * 2);
                    break;
                case "purify":
                    target?.Status.Remove(StatusKind.Diseased);
                    break;
                case "growth":
                    foreach (var t in _sim.World.Map.TilesInRadius(location, 3 + caster.Level / 4))
                        if (t.Plant != null && !t.Plant.Spec.GrazersOnly) t.Plant.Grow(t.Plant.Spec.MaxBiomass * 0.5f);
                    break;
                case "rain":
                    _sim.World.Weather.Force(WeatherKind.Rain, 12 + caster.Level * 2, now);
                    _sim.Events.Publish(new NewsEvent(now, $"{caster.Label} called down the rain.", 2, caster.Position));
                    break;
                case "charm":
                    if (target == null) break;
                    if (!Checks.Roll(rng, target.Abilities.Modifier(Ability.Wisdom), spell.Difficulty + mod).Success)
                        target.Relationships.Adjust(caster.Id, 15f, now);
                    break;
                case "inspire":
                    _sim.Creatures.Near(caster.Position, spell.Range, _scratch);
                    foreach (var o in _scratch)
                    {
                        if (!Disposition.AreAllied(caster, o)) continue;
                        o.Status.Apply(StatusKind.Inspired, now + 24);
                        o.Needs.TryGet(Needs.StandardNeeds.Social)?.Satisfy(0.3f);
                        o.Relationships.Adjust(caster.Id, 3f, now);
                    }
                    caster.Needs.TryGet(Needs.StandardNeeds.Social)?.Satisfy(0.4f);
                    break;
                case "raise":
                    RaiseDead(caster, location);
                    break;
            }
        }

        private void RaiseDead(Creature caster, GridPoint location)
        {
            var corpse = _sim.NearestCarcass(location, 1);
            var skeletonSpecies = _sim.Species.TryGet("skeleton");
            if (corpse == null || skeletonSpecies == null) return;
            _sim.RemoveCarcass(corpse);
            var thrall = _sim.Factory.CreateUndead(skeletonSpecies, corpse.Position, corpse.WasSapient ? corpse.Description : null);
            thrall.LeaderId = caster.Id;
            thrall.Status.Apply(StatusKind.Thrall, long.MaxValue);
            _sim.Spawn(thrall);

            // Witnesses are horrified.
            _sim.Creatures.Near(caster.Position, 6, _scratch, caster);
            foreach (var w in _scratch)
                if (w.Species.IsSapient) w.Relationships.Adjust(caster.Id, corpse.WasSapient ? -40f : -15f, _sim.Clock.Tick, hurt: Hurt.Necromancy);
            _sim.Events.Publish(new NewsEvent(_sim.Clock.Tick, $"{caster.Label} raised {thrall.Label} from the dead.", corpse.WasSapient ? 2 : 1, caster.Position));
        }
    }
}
