using System;
using System.Collections.Generic;
using FantasySim.Core;
using FantasySim.Needs;
using FantasySim.Simulation.Creatures;
using FantasySim.Simulation.Events;
using FantasySim.Simulation.Social;
using FantasySim.Simulation.Species;
using FantasySim.Stats;
using Groundwork.Dice;
using Groundwork.Foundation;

namespace FantasySim.Simulation.Combat
{
    /// <summary>
    /// d20 combat: attack roll + bonuses against armour class, damage dice, critical hits, morale,
    /// dragon fire, experience, epithets and grudges.
    /// </summary>
    public sealed class CombatSystem
    {
        private readonly Simulation _sim;
        private readonly Dictionary<EntityId, long> _lastBreath = new Dictionary<EntityId, long>();
        private readonly List<Creature> _scratch = new List<Creature>();
        /// <summary>For how many hours nothing wakes a creature that has slept through the first blow.</summary>
        private const int SoundSleep = 12;

        internal CombatSystem(Simulation sim) { _sim = sim; }

        /// <summary>Resolves one melee attack. Returns true if it hit.</summary>
        public bool Attack(Creature attacker, Creature defender)
        {
            if (!attacker.IsAlive || !defender.IsAlive) return false;
            var rng = _sim.Rng;
            long now = _sim.Clock.Tick;

            int roll = DiceRoll.D20.Roll(rng);
            bool knows = !defender.Species.IsSapient && _sim.Dragons.KnowsWeakSpot(attacker, defender);
            bool crit = roll == 20 || knows && roll >= 16;
            bool hit = crit || (roll != 1 && roll + attacker.AttackBonus >= defender.ArmorClass - (knows ? Dragons.DragonSystem.Opening : 0));
            int damage = 0;
            if (hit)
            {
                damage = attacker.Species.Attack.Roll(rng) + attacker.DamageBonus;
                if (crit) damage += attacker.Species.Attack.Roll(rng);
                if (knows) damage += Dragons.DragonSystem.Wound.Roll(rng) * (defender.IsSleeping ? 2 : 1);
                damage = Math.Max(1, damage);
                defender.Damage(damage);
            }
            if (attacker.Species.IsSapient) attacker.Skills.Practice(Skill.Melee, 1f, attacker.Abilities);

            _sim.Events.Publish(new AttackEvent(now, attacker, defender, hit, damage, attacker.Species.AttackVerb));
            Provoke(attacker, defender);

            if (defender.HitPoints <= 0f) Slay(attacker, defender, "slain by " + attacker.Label);
            return hit;
        }

        /// <summary>Dragon fire: a cone of flame that burns creatures and sets the land ablaze. Recharges over six hours.</summary>
        public bool BreatheFire(Creature dragon, GridPoint target)
        {
            long now = _sim.Clock.Tick;
            if (_lastBreath.TryGetValue(dragon.Id, out var last) && now - last < 6) return false;
            _lastBreath[dragon.Id] = now;
            var rng = _sim.Rng;
            dragon.Activity = "breathing fire";
            _sim.Creatures.Near(target, 1, _scratch);
            foreach (var victim in _scratch.ToArray())
            {
                if (victim == dragon || victim.Species.IsSapient && !victim.IsAdult(_sim.Clock)) continue; // the children are always the first to be brought away
                int dmg = new DiceRoll(6, 6).Roll(rng);
                // Dexterity save for half.
                if (Checks.Roll(rng, victim.Abilities.Modifier(Ability.Dexterity), 15).Success) dmg /= 2;
                victim.Damage(dmg);
                _sim.Events.Publish(new AttackEvent(now, dragon, victim, true, dmg, "breathes fire on"));
                Provoke(dragon, victim);
                if (victim.HitPoints <= 0f) Slay(dragon, victim, "burned by " + dragon.Label);
            }
            foreach (var t in _sim.World.Map.TilesInRadius(target, 1))
                if (rng.Chance(0.5f)) _sim.World.Ecology.Ignite(t.Position, now, _sim.Events, "dragonfire");
            foreach (var s in _sim.World.Structures.Near(target, 1)) s.Damage(40f);
            return true;
        }

        /// <summary>Deals non-melee damage (spells, divine wrath) with proper death handling.</summary>
        public void DealDamage(Creature? source, Creature victim, float amount, string cause)
        {
            if (!victim.IsAlive) return;
            victim.Damage(amount);
            if (source != null) Provoke(source, victim);
            if (victim.HitPoints <= 0f)
            {
                if (source != null) Slay(source, victim, cause);
                else _sim.Kill(victim, cause);
            }
        }

        private void Provoke(Creature attacker, Creature defender)
        {
            long now = _sim.Clock.Tick;
            defender.LastAttackedTick = now;
            defender.LastAttackerId = attacker.Id;
            if (defender.IsSleeping && defender.SleepsThroughUntil < now)
            {
                if (defender.Species.SleepsThroughChance > 0f && _sim.Rng.Chance(defender.Species.SleepsThroughChance)) defender.SleepsThroughUntil = now + SoundSleep;
                else defender.IsSleeping = false;
            }
            defender.Brain?.Interrupt();
            defender.Needs.TryGet(StandardNeeds.Safety)?.Set(0.1f);
            if (defender.Species.IsSapient) defender.Relationships.Adjust(attacker.Id, -15f, now, hurt: Hurt.Blow);
            defender.Memory.Remember(MemoryKind.Danger, attacker.Position, now);
        }

        /// <summary>How much better known someone is for killing this one.</summary>
        internal static float RenownFor(Creature victim) => victim.IsNamed ? 2f + victim.Level : 0.2f * victim.Species.SizeFactor;

        private void Slay(Creature killer, Creature victim, string cause)
        {
            long now = _sim.Clock.Tick;
            // Everything that is said about this day already calls them by their new name.
            if (IsDragonslayer(killer, victim)) killer.Epithet = Dragonslayer;
            _sim.Kill(victim, cause, killer);
            killer.Kills++;
            float xp = 10f + victim.Level * 15f + victim.Species.SizeFactor * 10f;
            int levels = killer.GainExperience(xp);
            if (levels > 0)
            {
                if (killer.Species.IsSapient) _sim.Factory.LearnSpells(killer);
                _sim.Events.Publish(new LevelUpEvent(now, killer, killer.Level));
            }
            killer.Renown += RenownFor(victim);

            // The kin and friends of a slain person hold a grudge.
            if (victim.Species.IsSapient)
            {
                _sim.Creatures.Near(victim.Position, 15, _scratch);
                foreach (var o in _scratch)
                {
                    if (!o.Species.IsSapient || o == killer) continue;
                    if (Disposition.IsKin(o, victim)) o.Relationships.Adjust(killer.Id, -60f, now, hurt: Hurt.Killing, about: victim.Id);
                    else if (o.Relationships.Opinion(victim.Id) > 30f) o.Relationships.Adjust(killer.Id, -30f, now, hurt: Hurt.Killing, about: victim.Id);
                }
            }

            AwardEpithet(killer, victim);
        }

        private const string Dragonslayer = "the Dragonslayer";
        private static bool IsDragonslayer(Creature killer, Creature victim) => killer.IsNamed && killer.Species.IsSapient && victim.Species.Root.Id == "dragon";

        private void AwardEpithet(Creature killer, Creature victim)
        {
            // Whatever someone was known for before, killing a dragon is greater.
            if (!killer.IsNamed || killer.Epithet != null && !IsDragonslayer(killer, victim)) return;
            string? epithet = null, reason = null;
            switch (victim.Species.Root.Id)
            {
                case "dragon": epithet = "the Dragonslayer"; reason = "slew the dragon " + victim.Name; break;
                case "troll": epithet = "the Trollbane"; reason = "felled the troll " + victim.Name; break;
                case "bear": if (killer.Species.IsSapient && killer.Kills >= 5) { epithet = "Bearsbane"; reason = "killed a great bear"; } break;
                case "unicorn": epithet = "the Accursed"; reason = "slew a unicorn"; break;
            }
            if (epithet == null && killer.Species.IsSapient && victim.Species.Is("wolf") && killer.Kills >= 5)
            { epithet = "the Wolfslayer"; reason = "has slain many wolves"; }
            if (epithet == null && killer.Kills >= 10 && killer.Species.IsSapient)
            { epithet = killer.Personality.Altruism < 0.35f ? "the Butcher" : "the Valiant"; reason = "has slain ten foes"; }
            if (epithet == null && killer.Species.Is("dragon") && victim.Species.IsSapient && _sim.Dragons.Of(killer)?.Toll >= 5)
            { epithet = "the Terror"; reason = "has killed five people"; }
            if (epithet == null) return;
            killer.Epithet = epithet;
            killer.Renown += 5f;
            _sim.Events.Publish(new EpithetEvent(_sim.Clock.Tick, killer, epithet, reason!));
        }
    }
}
