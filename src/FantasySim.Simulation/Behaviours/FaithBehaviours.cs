using System;
using System.Collections.Generic;
using FantasySim.Beliefs;
using FantasySim.Core;
using FantasySim.Simulation.Creatures;
using FantasySim.Simulation.Events;
using FantasySim.Simulation.Social;
using FantasySim.Stats;
using FantasySim.World.Structures;
using Groundwork.UtilityAI;

namespace FantasySim.Simulation.Behaviours
{
    /// <summary>Join the village at one of its yearly rites.</summary>
    public sealed class CelebrateBehaviour : CreatureBehaviour
    {
        private Settlement? _village;
        public override string Name => "Celebrate";

        public CelebrateBehaviour()
        {
            Consider("tradition", c => 0.5f + 0.5f * c.Self.Customs.Strength(_village!.Gathering!.Rite), ResponseCurve.Linear);
            Consider("wellbeing", c => 0.4f + 0.6f * c.Self.Needs.Wellbeing, ResponseCurve.Linear);
            Weight = 0.95f;
        }

        protected override bool IsAvailable(CreatureContext c)
        {
            if (c.IsInfant) return false;
            _village = c.Sim.Settlements.Get(c.Self.SettlementId);
            var rite = _village?.Gathering;
            return rite != null && rite.IsOn(c.Now) && _village!.Center.StepsTo(c.Self.Position) <= 20 && c.Self.Customs.Strength(rite.Rite) > 0.15f
                && !c.Sim.Influence.StaysAway(c.Self, _village);
        }

        protected override ActionStatus Run(CreatureContext c)
        {
            var rite = _village?.Gathering;
            if (rite == null || !rite.IsOn(c.Now)) return ActionStatus.Succeeded;
            c.SetActivity("on the way to the " + rite.Rite.Subject);
            var r = c.MoveTowards(_village!.Center, 3);
            if (r != MoveResult.Arrived) return Moving(r);
            c.Sim.Culture.Celebrate(c.Self, _village);
            return ActionStatus.Running;
        }
    }

    /// <summary>Pray at the shrine, or wherever one happens to be. Hard times bring even doubters to their knees.</summary>
    public sealed class PrayBehaviour : CreatureBehaviour
    {
        private Structure? _shrine;
        public override string Name => "Pray";

        public PrayBehaviour()
        {
            Consider("faith", c => 0.35f + 0.65f * c.Self.Belief.Faith, ResponseCurve.Linear);
            Consider("need", c => InTrouble(c) ? 1f : 0.25f + 0.5f * c.Self.Belief.Worship, ResponseCurve.Linear);
            Weight = 0.7f;
        }

        private static bool InTrouble(CreatureContext c) => c.Sim.Settlements.Get(c.Self.SettlementId)?.Trouble != null;

        protected override bool IsAvailable(CreatureContext c)
        {
            var self = c.Self;
            if (!c.IsAdult || self.Belief.Faith < 0.12f || self.Belief.Devotion < -0.1f) return false;
            bool trouble = InTrouble(c);
            return (trouble || self.Belief.Worship > 0.15f) && c.Now - self.LastPrayedTick > c.Clock.TicksPerDay * (trouble ? 0.5f : 2f);
        }

        protected override void Begin(CreatureContext c)
        {
            _shrine = c.Sim.Religion.ShrineOf(c.Sim.Settlements.Get(c.Self.SettlementId));
            if (_shrine != null && _shrine.Position.StepsTo(c.Self.Position) > 20) _shrine = null;
        }

        protected override ActionStatus Run(CreatureContext c)
        {
            if (_shrine != null)
            {
                c.SetActivity("walking to the shrine");
                var r = c.MoveTowards(_shrine.Position, 1);
                if (r != MoveResult.Arrived) return Moving(r);
            }
            var trouble = c.Sim.Settlements.Get(c.Self.SettlementId)?.Trouble;
            c.SetActivity(trouble == null ? "praying" : "praying for " + Prayer.Describe(trouble.Value));
            c.Sim.Religion.Pray(c.Self);
            return ActionStatus.Succeeded;
        }
    }

    /// <summary>Prophets, clerics and passionate followers speak to whoever is around.</summary>
    public sealed class PreachBehaviour : CreatureBehaviour
    {
        private long _lastSermon = -100000;
        private readonly List<Creature> _audience = new List<Creature>();
        public override string Name => "Preach";

        public PreachBehaviour()
        {
            Consider("conviction", c => Math.Max(c.Self.Belief.Worship, c.Self.Belief.Defiance) * 1.4f, ResponseCurve.Linear);
            Consider("wellbeing", c => 0.3f + 0.7f * c.Self.Needs.Wellbeing, ResponseCurve.Linear);
            Weight = 0.8f;
        }

        protected override bool IsAvailable(CreatureContext c)
        {
            var self = c.Self;
            if (!c.IsAdult || c.Clock.Daylight < 0.3f || c.Now - _lastSermon < c.Clock.TicksPerDay * 2) return false;
            var cult = c.Sim.Religion.Find(self.CultId);
            bool called = cult != null && (cult.ProphetId == self.Id || self.Abilities.Modifier(Ability.Charisma) >= 2)
                       || self.Calling == Calling.Cleric && self.Belief.Worship > 0.2f;
            return called && Listeners(c) >= 2;
        }

        private int Listeners(CreatureContext c)
        {
            _audience.Clear();
            foreach (var o in c.Senses.Nearby)
                if (o.Species.IsSapient && !o.IsSleeping && o.Position.StepsTo(c.Self.Position) <= 5) _audience.Add(o);
            return _audience.Count;
        }

        protected override ActionStatus Run(CreatureContext c)
        {
            if (Listeners(c) == 0) return ActionStatus.Failed;
            var cult = c.Sim.Religion.Find(c.Self.CultId);
            c.SetActivity(cult == null ? "preaching" : cult.Stance == Stance.Worship ? "preaching the word of " + cult.Name : "speaking against the gods");
            c.Sim.Religion.Preach(c.Self, _audience);
            _lastSermon = c.Now;
            return TicksRunning >= 3 ? ActionStatus.Succeeded : ActionStatus.Running;
        }
    }

    /// <summary>Rebels against the gods tear down their shrines, usually when nobody is looking.</summary>
    public sealed class DesecrateBehaviour : CreatureBehaviour
    {
        private Structure? _shrine;
        public override string Name => "Desecrate";

        public DesecrateBehaviour()
        {
            Consider("anger", c => c.Self.Belief.Defiance * 1.3f, ResponseCurve.Linear);
            Consider("nerve", c => 0.3f + 0.7f * c.Self.Personality.Bravery, ResponseCurve.Linear);
            Consider("cover", c => c.Clock.IsNight ? 1f : 0.4f, ResponseCurve.Linear);
            Weight = 0.8f;
        }

        protected override bool IsAvailable(CreatureContext c)
        {
            var self = c.Self;
            if (!c.IsAdult || self.CultId == 0 || self.Belief.Defiance < 0.3f) return false;
            _shrine = c.Sim.Religion.ShrineOf(c.Sim.Settlements.Get(self.SettlementId));
            return _shrine != null && _shrine.Position.StepsTo(self.Position) <= 20;
        }

        protected override ActionStatus Run(CreatureContext c)
        {
            var self = c.Self;
            if (_shrine == null || _shrine.IsRuined) return ActionStatus.Failed;
            c.SetActivity("creeping toward the shrine");
            var r = c.MoveTowards(_shrine.Position, 1);
            if (r != MoveResult.Arrived) return Moving(r);
            c.SetActivity("tearing down the shrine");
            _shrine.Damage(20f + 5f * Math.Max(0, self.Abilities.Modifier(Ability.Strength)));
            foreach (var w in c.Senses.Nearby)
                if (w.Species.IsSapient && !w.IsSleeping && w.Belief.Worship > 0.15f && w.Position.StepsTo(self.Position) <= 5)
                    w.Relationships.Adjust(self.Id, -20f, c.Now, hurt: Hurt.Shrine);
            if (!_shrine.IsRuined) return ActionStatus.Running;

            var village = c.Sim.Settlements.Get(self.SettlementId);
            c.Sim.Events.Publish(new NewsEvent(c.Now, $"{self.Label} tore down the shrine{(village == null ? "" : " of " + village.Name)} in the name of {c.Sim.Religion.Find(self.CultId)?.Name ?? "no god"}.", 3, _shrine.Position));
            self.Renown += 2f;
            return ActionStatus.Succeeded;
        }
    }
}
