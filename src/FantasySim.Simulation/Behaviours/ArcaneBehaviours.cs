using System;
using System.Linq;
using FantasySim.Core;
using FantasySim.Magic;
using FantasySim.Needs;
using FantasySim.Simulation.Arcana;
using FantasySim.Simulation.Creatures;
using FantasySim.Simulation.Social;
using FantasySim.World.Map;
using Groundwork.Foundation;
using Groundwork.UtilityAI;

namespace FantasySim.Simulation.Behaviours
{
    /// <summary>Heal the wounded and cure the sick with spells or herbs.</summary>
    public sealed class HealBehaviour : CreatureBehaviour
    {
        private Creature? _patient;
        private float _need;
        public override string Name => "Heal";

        public HealBehaviour()
        {
            Consider("need", c => _need, ResponseCurve.Linear);
            Consider("compassion", c => 0.3f + c.Self.Personality.Altruism * 0.7f, ResponseCurve.Linear);
            Weight = 1.2f;
        }

        private static bool CanHeal(Creature self)
            => self.Spells.Knows(SpellCatalog.CureWounds.Id) || self.Spells.Knows(SpellCatalog.Purify.Id) || self.Inventory.Herbs >= 1f;

        protected override bool IsAvailable(CreatureContext c)
        {
            var self = c.Self;
            if (!self.Species.IsSapient || !CanHeal(self)) return false;
            _patient = null; _need = 0f;
            bool hasSpell = self.Spells.Knows(SpellCatalog.CureWounds.Id) && self.Mana.CanSpend(SpellCatalog.CureWounds.ManaCost);
            if (!hasSpell && self.Inventory.Herbs < 1f && !self.Spells.Knows(SpellCatalog.Purify.Id)) return false;

            void Consider(Creature o)
            {
                if (o.IsUndead || !o.Species.IsSapient) return;
                float n = 1f - o.HealthFraction;
                if (o.Status.Has(StatusKind.Diseased) && self.Spells.Knows(SpellCatalog.Purify.Id)) n = Math.Max(n, 0.7f);
                if (n < 0.3f) return;
                if (o != self && !Disposition.AreAllied(self, o) && self.Personality.Altruism < 0.6f) return;
                if (n > _need) { _need = n; _patient = o; }
            }
            Consider(self);
            foreach (var o in c.Senses.Nearby) Consider(o);
            return _patient != null;
        }

        protected override ActionStatus Run(CreatureContext c)
        {
            var self = c.Self;
            if (_patient == null || !_patient.IsAlive) return ActionStatus.Failed;
            self.TargetId = _patient.Id;
            c.SetActivity(_patient == self ? "tending wounds" : "healing " + _patient.Name);
            var r = c.MoveTowards(_patient.Position, 1);
            if (r != MoveResult.Arrived) return TicksRunning > 10 ? ActionStatus.Failed : Moving(r);

            if (_patient.Status.Has(StatusKind.Diseased) && self.Spells.Knows(SpellCatalog.Purify.Id))
                c.Sim.Spells.TryCast(self, SpellCatalog.Purify, _patient, _patient.Position);
            else if (self.Spells.Knows(SpellCatalog.CureWounds.Id) && c.Sim.Spells.TryCast(self, SpellCatalog.CureWounds, _patient, _patient.Position)) { }
            else if (self.Inventory.TakeHerbs(1f) > 0f)
            {
                _patient.Heal(6f + self.Skills.Rank(Stats.Skill.Healing));
                self.Skills.Practice(Stats.Skill.Healing, 2f, self.Abilities);
            }
            else return ActionStatus.Failed;

            if (_patient != self) _patient.Relationships.Adjust(self.Id, 10f, c.Now);
            return ActionStatus.Succeeded;
        }
    }

    /// <summary>
    /// Utility magic: druids bless crops and call rain, bards inspire, wizards ward themselves,
    /// clerics bless champions and necromancers raise the dead.
    /// </summary>
    public sealed class ArcaneBehaviour : CreatureBehaviour
    {
        private SpellDefinition? _spell;
        private Creature? _target;
        private GridPoint _location;
        private float _value;
        public override string Name => "Spellcraft";

        public ArcaneBehaviour()
        {
            Consider("value", c => _value, ResponseCurve.Linear);
            Consider("mana", c => c.Self.Mana.Fraction, ResponseCurve.Linear);
            Weight = 0.9f;
        }

        protected override bool IsAvailable(CreatureContext c)
        {
            var self = c.Self;
            if (self.Spells.IsEmpty || !self.Mana.HasMagic || self.IsSleeping) return false;
            _spell = null; _target = null; _value = 0f;

            void Offer(SpellDefinition s, float value, Creature? target, GridPoint loc)
            {
                if (value <= _value || !self.Spells.Knows(s.Id) || !self.Spells.IsReady(s, c.Now) || !self.Mana.CanSpend(s.ManaCost)) return;
                _spell = s; _value = value; _target = target; _location = loc;
            }

            // Druid: bless growth where food is scarce, call rain in drought or fire.
            if (self.Spells.Knows(SpellCatalog.BlessGrowth.Id))
            {
                var anchor = c.Home?.Position ?? self.Position;
                int plants = 0, empty = 0;
                foreach (var t in c.Map.TilesInRadius(anchor, 4))
                {
                    if (t.Plant == null || t.Plant.Spec.GrazersOnly) continue;
                    plants++;
                    if (t.Plant.Fullness < 0.4f) empty++;
                }
                if (plants > 2) Offer(SpellCatalog.BlessGrowth, (float)empty / plants * (c.Clock.Season == Season.Winter ? 0.3f : 1f), null, anchor);
            }
            if (self.Spells.Knows(SpellCatalog.CallRain.Id))
            {
                float dryness = 1f - c.Map[self.Position].Moisture;
                float fire = c.World.Ecology.BurningTiles > 0 ? 0.6f : 0f;
                if (!c.World.Weather.IsPrecipitating) Offer(SpellCatalog.CallRain, Math.Max(fire, dryness - 0.5f), null, self.Position);
            }
            // Bard: inspire a crowd, especially when threatened or lonely.
            if (self.Spells.Knows(SpellCatalog.Inspire.Id))
            {
                int allies = c.Senses.Nearby.Count(o => Disposition.AreAllied(self, o) && o.Species.IsSapient);
                if (allies >= 3) Offer(SpellCatalog.Inspire, 0.3f + c.Senses.ThreatLevel * 0.5f + c.Urgency(StandardNeeds.Social) * 0.3f, null, self.Position);
            }
            // Wizard: ward when danger looms.
            if (self.Spells.Knows(SpellCatalog.ArcaneWard.Id) && !self.Status.Has(StatusKind.Warded) && c.Senses.ThreatLevel > 0.3f)
                Offer(SpellCatalog.ArcaneWard, 0.7f, self, self.Position);
            // Cleric: bless the settlement's leader or a fighting ally.
            if (self.Spells.Knows(SpellCatalog.Bless.Id))
            {
                var settlement = c.Sim.Settlements.Get(self.SettlementId);
                var leader = settlement == null ? null : c.Sim.Creatures.Get(settlement.LeaderId);
                if (leader != null && !leader.Status.Has(StatusKind.Blessed) && leader.Position.StepsTo(self.Position) < c.Senses.Radius)
                    Offer(SpellCatalog.Bless, 0.25f, leader, leader.Position);
            }
            // Necromancer: raise thralls from fresh corpses.
            if (self.Spells.Knows(SpellCatalog.RaiseDead.Id))
            {
                int thralls = c.Sim.Creatures.All.Count(o => o.IsUndead && o.LeaderId == self.Id);
                var corpse = c.Sim.NearestCarcass(self.Position, c.Senses.Radius);
                if (corpse != null && thralls < 1 + self.Level / 3 && !c.Sim.Ambitions.LivesAlone(self))
                    Offer(SpellCatalog.RaiseDead, 0.6f * (1f - self.Personality.Altruism), null, corpse.Position);
            }
            return _spell != null;
        }

        protected override ActionStatus Run(CreatureContext c)
        {
            if (_spell == null) return ActionStatus.Failed;
            c.SetActivity("casting " + _spell.Name);
            var dest = _target?.Position ?? _location;
            if (_spell.Range >= 0 && c.Self.Position.StepsTo(dest) > Math.Max(0, _spell.Range))
            {
                var r = c.MoveTowards(dest, Math.Max(0, _spell.Range));
                if (r != MoveResult.Arrived) return TicksRunning > 12 ? ActionStatus.Failed : Moving(r);
            }
            c.Sim.Spells.TryCast(c.Self, _spell, _target, dest);
            return ActionStatus.Succeeded;
        }
    }

    /// <summary>Wander and explore. The curious roam far; homebodies stay near home.</summary>
    public sealed class ExploreBehaviour : CreatureBehaviour
    {
        private GridPoint _goal;
        public override string Name => "Explore";

        public ExploreBehaviour()
        {
            Consider("restless", c => 0.05f + c.Self.Personality.Curiosity * 0.1f + Searching(c), ResponseCurve.Linear);
        }

        // Hungry or thirsty creatures who know of nothing nearby go looking.
        private static float Searching(CreatureContext c)
            => Math.Max(c.Urgency(StandardNeeds.Hunger), c.Urgency(StandardNeeds.Thirst)) * 0.25f;

        protected override void Begin(CreatureContext c)
        {
            var self = c.Self;
            var home = c.Home;
            bool roam = home == null || self.Personality.Curiosity > 0.65f || Searching(c) > 0.15f;
            var anchor = roam ? self.Position : home!.Position;
            int radius = roam ? 8 + (int)(self.Personality.Curiosity * 12) : 5;
            _goal = c.RandomPointNear(anchor, radius);
        }

        protected override ActionStatus Run(CreatureContext c)
        {
            c.SetActivity(c.Self.IsUndead ? "shambling" : "wandering");
            var r = c.MoveTowards(_goal);
            // Note anything useful seen on the way.
            var tile = c.Map[c.Self.Position];
            if (tile.Timber >= 1f) c.Self.Memory.Remember(MemoryKind.Timber, tile.Position, c.Now);
            if (tile.IsCave) c.Self.Memory.Remember(MemoryKind.Shelter, tile.Position, c.Now);
            return r == MoveResult.Moving && TicksRunning < 24 ? ActionStatus.Running : ActionStatus.Succeeded;
        }
    }

    /// <summary>Do nothing in particular. Ensures there is always a valid choice.</summary>
    public sealed class IdleBehaviour : CreatureBehaviour
    {
        public override string Name => "Idle";
        public IdleBehaviour() { Weight = 0.05f; }
        protected override ActionStatus Run(CreatureContext c)
        {
            c.SetActivity(c.Self.IsUndead ? "standing motionless" : "resting");
            return TicksRunning > 2 ? ActionStatus.Succeeded : ActionStatus.Running;
        }
    }
}
