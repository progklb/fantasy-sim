using System;
using FantasySim.Needs;
using FantasySim.Simulation.Arcana;
using FantasySim.Simulation.Creatures;
using FantasySim.Simulation.Social;
using FantasySim.Simulation.Species;
using Groundwork.Foundation;
using Groundwork.UtilityAI;

namespace FantasySim.Simulation.Behaviours
{
    /// <summary>Run from danger, toward home or allies if possible.</summary>
    public sealed class FleeBehaviour : CreatureBehaviour
    {
        public override string Name => "Flee";

        public FleeBehaviour()
        {
            Consider("fear", c => Fear(c), ResponseCurve.Linear);
            Weight = 1.2f;
        }

        private static float Fear(CreatureContext c)
        {
            var self = c.Self;
            float threat = c.Senses.ThreatLevel;
            float courage = self.Personality.Bravery * 0.6f + (self.Status.Has(StatusKind.Inspired) ? 0.2f : 0f);
            float wounded = 1f - self.HealthFraction;
            float fear = threat * (1f - courage) * (1f + wounded);
            // Desperation overrides fear: a starving creature takes risks.
            float desperate = 0f;
            foreach (var n in self.Needs)
                if (n.Definition.HarmRate > 0f) desperate = Math.Max(desperate, n.Urgency);
            fear *= 1f - desperate * 0.7f;
            // Fear fades if the danger is not actually closing in.
            if (c.Senses.Threat != null && c.Senses.Threat.TargetId != self.Id && c.Senses.Threat.Position.StepsTo(self.Position) > 3) fear *= 0.6f;
            return MathUtil.Clamp01(fear);
        }

        protected override bool IsAvailable(CreatureContext c) => !c.Self.IsUndead && c.Senses.Threat != null && c.Senses.ThreatLevel > 0.3f && !c.Sim.Ambitions.StandsFirm(c.Self, c.Senses.Threat);

        protected override ActionStatus Run(CreatureContext c)
        {
            var threat = c.Senses.Threat;
            if (threat == null || !threat.IsAlive || threat.Position.StepsTo(c.Self.Position) > c.Senses.Radius)
                return ActionStatus.Succeeded;
            c.Self.IsSleeping = false;
            c.SetActivity("fleeing from " + threat.Label);
            var home = c.Home;
            if (home != null && home.Position.StepsTo(threat.Position) > home.Position.StepsTo(c.Self.Position))
            {
                var r = c.MoveTowards(home.Position);
                if (r != MoveResult.Blocked) return TicksRunning > 12 ? ActionStatus.Succeeded : ActionStatus.Running;
            }
            c.MoveAwayFrom(threat.Position);
            return TicksRunning > 12 ? ActionStatus.Succeeded : ActionStatus.Running;
        }
    }

    /// <summary>Fight an enemy: defend kin, settle grudges, drive off predators, or (for the undead) kill the living.</summary>
    public sealed class AttackBehaviour : CreatureBehaviour
    {
        private Creature? _enemy;
        private float _hostility;
        private bool _inBattle;
        public override string Name => "Attack";

        public AttackBehaviour()
        {
            Consider("hostility", c => _hostility, ResponseCurve.Linear);
            Consider("confidence", c => Confidence(c), ResponseCurve.Linear);
            Weight = 1.2f;
        }

        private float Confidence(CreatureContext c)
        {
            if (_enemy == null) return 0f;
            var self = c.Self;
            if (self.IsUndead) return 1f;
            float ratio = self.CombatPower / Math.Max(1f, _enemy.CombatPower);
            // Allies nearby embolden.
            int allies = 0;
            foreach (var o in c.Senses.Nearby) if (Disposition.AreAllied(self, o) && o.Position.StepsTo(_enemy.Position) < 5) allies++;
            ratio *= 1f + allies * 0.4f;
            float bravery = self.Personality.Bravery + (self.Status.Has(StatusKind.Inspired) ? 0.3f : 0f);
            float confidence = MathUtil.Clamp01(ratio * 0.5f + bravery * 0.4f);
            // In battle people hold the line beside their neighbours until they are badly hurt.
            if (_inBattle) return self.HealthFraction < 0.25f + 0.25f * (1f - self.Personality.Bravery) ? 0.1f : Math.Max(0.75f, confidence);
            return confidence * self.HealthFraction;
        }

        protected override bool IsAvailable(CreatureContext c)
        {
            var self = c.Self;
            if (c.IsInfant || self.Species.IsSapient && !c.IsAdult) return false; // children run
            _enemy = null; _hostility = 0f;
            foreach (var o in c.Senses.Nearby)
            {
                float h = Disposition.Hostility(c.Sim, self, o);
                if (h <= 0f) continue;
                h *= 1f - self.Position.StepsTo(o.Position) / (c.Senses.Radius + 4f);
                if (h > _hostility) { _hostility = h; _enemy = o; }
            }
            _inBattle = _enemy != null && (self.SettlementId != 0 && c.Sim.War.BattleHostility(self, _enemy) > 0f || c.Sim.Bandits.FightHostility(self, _enemy) > 0f);
            _hostility = _inBattle ? Math.Max(0.7f, _hostility) : _hostility * (0.5f + self.Personality.Aggression * 0.5f);
            return _enemy != null && _hostility > 0.12f;
        }

        protected override ActionStatus Run(CreatureContext c)
        {
            var self = c.Self;
            if (_enemy == null || !_enemy.IsAlive) return ActionStatus.Succeeded;
            if (TicksRunning > 20 || _enemy.Position.StepsTo(self.Position) > c.Senses.Radius + 3) return ActionStatus.Failed;
            // Beasts defend themselves; once an enemy breaks and runs, honour is satisfied.
            if (!self.Species.IsSapient && !self.IsUndead && (_enemy.CurrentBehaviour == "Flee" || _enemy.Position.StepsTo(self.Position) > 3))
                return ActionStatus.Succeeded;
            // In war it is enough to drive the enemy off.
            if (self.Species.IsSapient && _enemy.CurrentBehaviour == "Flee" && _enemy.Position.StepsTo(self.Position) > 1
                && c.Sim.Diplomacy.Ledger.AtWar(self.SettlementId, _enemy.SettlementId))
                return ActionStatus.Succeeded;
            self.TargetId = _enemy.Id;
            self.IsSleeping = false;
            c.SetActivity("fighting " + _enemy.Label);

            int dist = self.Position.StepsTo(_enemy.Position);
            if (self.Species.Has(Trait.FireBreath) && dist <= 3 && c.Sim.Combat.BreatheFire(self, _enemy.Position)) return ActionStatus.Running;
            // Casters prefer spells at range.
            if (dist > 1)
            {
                if (TryOffensiveSpell(c, dist)) return ActionStatus.Running;
            }
            var r = c.MoveTowards(_enemy.Position, 1);
            if (r == MoveResult.Blocked) return ActionStatus.Failed;
            if (self.Position.StepsTo(_enemy.Position) <= 1)
            {
                if (!TryOffensiveSpell(c, 1)) c.Sim.Combat.Attack(self, _enemy);
            }
            return _enemy.IsAlive ? ActionStatus.Running : ActionStatus.Succeeded;
        }

        private bool TryOffensiveSpell(CreatureContext c, int dist)
        {
            var self = c.Self;
            foreach (var spell in new[] { SpellCatalog.Firebolt, SpellCatalog.DrainLife })
            {
                if (!self.Spells.Knows(spell.Id) || dist > spell.Range) continue;
                if (c.Sim.Spells.TryCast(self, spell, _enemy, _enemy!.Position)) return true;
            }
            return false;
        }
    }
}
